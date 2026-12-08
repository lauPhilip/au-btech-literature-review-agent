using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Checking every citation of the written paper against the kept page text of the source it cites, and repairing the
// rejected ones once. The prose is cleaned of Markdown, citations outside the reference list are stripped, and every
// cited sentence goes through the shared grounding check. Only the kept page text is evidence: no search summary as a
// stand-in, and no extraction quotes for a source whose kept text is missing or no longer matches its fingerprint, so
// such a source is unverifiable rather than judged on what was once read from it. The answers the model wrote come
// first, as the paper prints them; the answers in code are counted, not written, so they are not checked. The check
// cache is keyed on the model that answers the checks, so a verdict of the main model is not reused as the fast
// model's. A failed check puts the run back to "Written". Once the check is saved, the paper checks itself in code
// (MultivocalSelfCheck, self-check.json); a self-check that fails is logged and the run goes on.
public sealed partial class MultivocalWriter
{
    public async Task<MultivocalPaperFile> CheckAsync(Guid runId, string? editKey, IProgress<string>? progress = null)
    {
        if (!_runs.CanEdit(runId, editKey)) throw new InvalidOperationException("Only the browser that planned this run can check its paper.");
        if (!Running.TryAdd(runId, true)) throw new InvalidOperationException("This run's paper is being checked already.");
        string folder = _runs.FolderOf(runId);
        try
        {
            var header = _runs.LoadHeader(runId) ?? throw new InvalidOperationException("This run could not be found.");
            if (header.Stage is not (StageWritten or StageChecking)) throw new InvalidOperationException("This run's paper has been checked already.");
            var input = _reporter.LoadInput(runId) ?? throw new InvalidOperationException("Synthesise the run first.");
            var file = Load(runId) ?? throw new InvalidOperationException("Write the paper first.");
            await RunHeader.WriteAsync(folder, header with { Stage = StageChecking });

            bool fast = _checkModel != _model;
            var cache = new CheckCache(_cache, _checkModel, fast ? _model : null);
            var audit = await CheckPaperAsync(_chat(), input, file, page => _pages.ReadText(runId, page), _parallelism, progress, cache);
            file.CheckModel = fast ? _checkModel : null;
            await SafeFile.WriteAllTextAsync(Path.Join(folder, AuditFile), JsonSerializer.Serialize(audit, Json));
            await SafeFile.WriteAllTextAsync(Path.Join(folder, PaperFile), JsonSerializer.Serialize(file, Json));
            await SelfCheckAsync(runId, folder, input, file, audit);
            await RunHeader.WriteAsync(folder, header with { Stage = StageChecked });
            return file;
        }
        catch
        {
            if (_runs.LoadHeader(runId) is { Stage: StageChecking } current)
                await RunHeader.WriteAsync(folder, current with { Stage = StageWritten });
            throw;
        }
        finally
        {
            Running.TryRemove(runId, out _);
        }
    }

    private async Task SelfCheckAsync(Guid runId, string folder, MultivocalReportInput input, MultivocalPaperFile file, MultivocalCitationAudit audit)
    {
        try { await MultivocalSelfCheck.WriteAsync(folder, input, file, audit, page => _pages.ReadText(runId, page)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
        {
            _log.LogWarning("Run {RunId}: the self-check was not written: {Message}", runId, LogText.Sanitize(ex.Message));
        }
    }

    public const string RationaleField = "rationale";
    public const string DiscussionField = "discussion";
    public const string SummaryField = "summary";
    public const string LimitationsField = "limitations";
    public const string ImplicationsField = "implications";
    public const string FutureResearchField = "future-research";
    public const string ConclusionField = "conclusion";

    private static IEnumerable<(string Field, Func<MultivocalPaperFile, string> Get, Action<MultivocalPaperFile, string> Set)> ClosingParts() => new (string, Func<MultivocalPaperFile, string>, Action<MultivocalPaperFile, string>)[]
    {
        (LimitationsField, f => f.Limitations, (f, t) => f.Limitations = t),
        (ImplicationsField, f => f.Implications, (f, t) => f.Implications = t),
        (FutureResearchField, f => f.FutureResearch, (f, t) => f.FutureResearch = t),
        (ConclusionField, f => f.Conclusion, (f, t) => f.Conclusion = t),
    };

    public static async Task<MultivocalCitationAudit> CheckPaperAsync(IChatCompletionService chat, MultivocalReportInput input, MultivocalPaperFile file,
        Func<PageSnapshot, string?> readText, int parallelism, IProgress<string>? progress = null, CheckCache? cache = null)
    {
        var (evidence, _) = MultivocalEvidence.Build(input, readText);
        int referenceCount = evidence.Sources.Count;
        var audit = new MultivocalCitationAudit { ReferenceListSize = referenceCount };

        string Plain(string text, string field)
        {
            var (clean, changes) = ProseCleaner.Clean(text, field, "source");
            audit.FormattingChanges.AddRange(changes);
            return clean;
        }
        var fields = new List<(string Field, string Text)> { (RationaleField, Plain(file.Rationale, RationaleField)) };
        fields.AddRange(file.Results.Where(r => r.Kind == "theme").Select(r => (r.Field, Plain(r.Text, r.Field))));
        fields.AddRange(file.Answers.Where(a => a.Kind == "written").Select(a => (a.Field, Plain(a.Text, a.Field))));
        fields.Add((DiscussionField, Plain(file.Discussion, DiscussionField)));
        fields.AddRange(ClosingParts().Where(p => !string.IsNullOrWhiteSpace(p.Get(file))).Select(p => (p.Field, Plain(p.Get(file), p.Field))));
        if (file.SummaryItems.Count > 0) fields.Add((SummaryField, string.Join("\n", file.SummaryItems.Select(i => Plain(i, SummaryField)))));
        for (int i = 0; i < fields.Count; i++)
        {
            var validation = CitationValidator.ValidateAndStrip(fields[i].Text, referenceCount, fields[i].Field);
            fields[i] = (fields[i].Field, validation.CleanedText);
            audit.Details.AddRange(validation.Stripped);
        }
        audit.InvalidMarkersStripped = audit.Details.Count;

        var sources = evidence.Sources.Where(s => s.Text != null).Select(s => s.Text! with { Abstract = "" }).ToList();
        var withText = sources.Where(s => s.HasFullText).Select(s => s.ReferenceNumber).ToHashSet();
        var quotes = evidence.VerifiedQuotes().Where(q => withText.Contains(q.Key)).ToDictionary(q => q.Key, q => q.Value);
        var grounding = await Grounding.CheckAndRepairAsync(chat, fields, sources, quotes, referenceCount,
            new GroundingOptions(parallelism, SecondCheck: true, Repair: true, Review: input.Planned.Plan.ReviewKind, Cache: cache),
            checking: count => progress?.Report($"Checking {count} citations against the kept pages"),
            checkProgress: (second, done, total) => progress?.Report($"{(second ? "Second check" : "First check")}: {done} of {total} sources"),
            repairing: count => progress?.Report($"Repairing {count} citations and checking them again"));

        var text = grounding.Fields.ToDictionary(f => f.Field, f => f.Text);
        file.Rationale = text.GetValueOrDefault(RationaleField, file.Rationale);
        foreach (var result in file.Results.Where(r => r.Kind == "theme"))
            result.Text = text.GetValueOrDefault(result.Field, result.Text);
        file.Discussion = text.GetValueOrDefault(DiscussionField, file.Discussion);
        foreach (var answer in file.Answers.Where(a => a.Kind == "written"))
            answer.Text = text.GetValueOrDefault(answer.Field, answer.Text);
        foreach (var (field, get, set) in ClosingParts())
            set(file, text.GetValueOrDefault(field, get(file)));
        if (text.TryGetValue(SummaryField, out var summary))
        {
            var items = summary.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            if (items.Count > 0) file.SummaryItems = items;
        }

        var cited = new SortedSet<int>(grounding.Fields.SelectMany(f => ThematicSynthesis.CitedIn(f.Text)).Where(r => r >= 1 && r <= referenceCount));
        audit.SourcesCited = cited.Count;
        for (int reference = 1; reference <= referenceCount; reference++)
        {
            if (cited.Contains(reference)) continue;
            var theme = evidence.Themes.FirstOrDefault(t => t.Sources.Contains(reference));
            string? leftOut = ThemeCoverage.LeftOutReason(file.Coverage, reference, id => evidence.Themes.FirstOrDefault(t => t.Id == id)?.Name ?? id);
            audit.NotCited.Add(new UncitedSource(reference, leftOut != null ? leftOut : theme != null && theme.Sources.Count > ReviewWriter.CiteEveryUpTo
                ? $"in the theme \"{theme.Name}\" of {theme.Sources.Count} sources, which is synthesised from those that report its claims most directly; not cited after the peer review and the citation repair"
                : theme != null
                ? "in a theme, but not cited after the fill pass, the peer review and the citation repair"
                : "in no theme the model writes about; its findings answer a question in code or were left out"));
        }
        audit.InitialSupportSummary = grounding.BeforeRepair;
        audit.SupportSummary = CitationSupportSummary.From(grounding.Checks, grounding.Removed.Count);
        audit.Repairs = grounding.Repairs;
        audit.RemovedCitations = grounding.Removed;
        audit.SenseChecks = grounding.Sense ?? new();
        audit.SupportChecks = grounding.Checks;
        file.CheckedUtc = DateTime.UtcNow;
        file.Checks = audit.SupportSummary;
        return audit;
    }
}
