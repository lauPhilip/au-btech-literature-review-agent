using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Writing the web report and checking every citation in it (docs/roadmap/grey-review.md, step W-5). The text is cleaned
// of Markdown, citations outside the numbered sources are stripped, and every cited sentence goes through the shared
// grounding check (Verification/Grounding.cs) against the run's own snapshot of the page it cites, read again only while
// its SHA-256 still matches; a page whose snapshot is missing or changed has no text, so its citations are unverifiable
// rather than judged on what was once read. The finding quotes of a page, already found in its snapshot, are its verified
// quotes. Rejected citations are repaired once, a second pass removes what is still not supported, and the result is
// what web-report.json keeps; every verdict and repair is in web-citation-audit.json, with the sources no sentence cites
// after the check. references.bib and references.ris are written in code from the numbered sources (GreyReferences),
// with no year, since the date a page was published is not known to the run; each gives the date it was read.
public sealed partial class WebReportWriter
{
    public async Task<WebReportFile> WriteAsync(Guid runId, string? editKey, IProgress<string>? progress = null)
    {
        if (!_runs.CanEdit(runId, editKey)) throw new InvalidOperationException("Only the browser that planned this run can write its report.");
        var planned = _planner.Load(runId) ?? throw new InvalidOperationException("This run has no web review plan.");
        var header = _runs.LoadHeader(runId) ?? throw new InvalidOperationException("This run could not be found.");
        if (header.Stage is not (WebThemer.StageThemed or StageWriting)) throw new InvalidOperationException("This run is not ready for its report.");
        var pages = _reader.Load(runId) ?? throw new InvalidOperationException("This run has no pages on file.");
        var findings = _finder.Load(runId) ?? throw new InvalidOperationException("This run has no findings on file.");
        var themes = _themer.Load(runId) ?? throw new InvalidOperationException("This run has no themes on file.");
        string folder = _runs.FolderOf(runId);
        await RunHeader.WriteAsync(folder, header with { Stage = StageWriting });
        try
        {
            var sources = Sources(pages, LoadSearch(folder), findings, themes);
            var file = new WebReportFile { RunId = runId, WrittenUtc = DateTime.UtcNow, Model = _model, Sources = sources };
            var audit = new MultivocalCitationAudit { ReferenceListSize = sources.Count };
            if (themes.Themes.Count > 0 && sources.Count > 0)
            {
                progress?.Report($"Writing the report on {themes.Themes.Count} themes");
                Answer answer;
                using (LlmStage.Begin("synthesis"))
                    answer = await LlmJson.GetAsync<Answer>(_chat(), Prompt(planned.Plan.Question, findings, themes, sources), LlmJson.JsonMode(0), a => Problem(a, themes, sources));
                Fill(file, answer, themes);
                audit = await CheckAsync(_chat(), file, findings, source => ReadText(folder, pages, source), progress);
            }
            await SafeFile.WriteAllTextAsync(Path.Join(folder, AuditFile), JsonSerializer.Serialize(audit, Json));
            await SafeFile.WriteAllTextAsync(Path.Join(folder, ReportFile), JsonSerializer.Serialize(file, Json));
            var references = References(file);
            await SafeFile.WriteAllTextAsync(Path.Join(folder, GreyReferences.BibFile), GreyReferences.ToBibTeX(references));
            await SafeFile.WriteAllTextAsync(Path.Join(folder, GreyReferences.RisFile), GreyReferences.ToRis(references));
            await RunHeader.WriteAsync(folder, header with { Stage = StageReported });
            return file;
        }
        catch
        {
            await RunHeader.WriteAsync(folder, header with { Stage = WebThemer.StageThemed });
            throw;
        }
    }

    public static void Fill(WebReportFile file, Answer answer, WebThemesFile themes)
    {
        file.Answer = ReviewInputGuard.Normalize(answer.Summary, singleLine: true).Trim();
        for (int i = 0; i < themes.Themes.Count; i++)
            file.Sections.Add(new WebReportSection
            {
                Theme = themes.Themes[i].Name,
                Field = WebReportFile.ThemeField(i),
                Text = ReviewInputGuard.Normalize(answer.Themes[i].Text, singleLine: true).Trim(),
            });
    }

    public static async Task<MultivocalCitationAudit> CheckAsync(IChatCompletionService chat, WebReportFile file, WebFindingsFile findings,
        Func<WebReportSource, string?> readText, IProgress<string>? progress = null)
    {
        int count = file.Sources.Count;
        var audit = new MultivocalCitationAudit { ReferenceListSize = count };
        var fields = new List<(string Field, string Text)>();
        foreach (var (field, written) in file.Fields())
        {
            var (clean, changes) = ProseCleaner.Clean(written, field, "page");
            audit.FormattingChanges.AddRange(changes);
            var validation = CitationValidator.ValidateAndStrip(clean, count, field);
            audit.Details.AddRange(validation.Stripped);
            fields.Add((field, validation.CleanedText));
        }
        audit.InvalidMarkersStripped = audit.Details.Count;

        var byId = findings.All.ToDictionary(f => f.Id, StringComparer.Ordinal);
        var sources = file.Sources.Select(s => new ReferencedPaper(s.Number, s.Url, s.Title, "", MultivocalEvidence.Chunks(s.Url, readText(s)))).ToList();
        var withText = sources.Where(s => s.HasFullText).Select(s => s.ReferenceNumber).ToHashSet();
        var quotes = file.Sources.Where(s => withText.Contains(s.Number))
            .ToDictionary(s => s.Number, s => (IReadOnlyList<string>)s.Findings.Where(byId.ContainsKey).Select(id => byId[id].Quote).ToList());
        var grounding = await Grounding.CheckAndRepairAsync(chat, fields, sources, quotes, count,
            new GroundingOptions(Parallel, SecondCheck: true, Repair: true, Review: Review),
            checking: n => progress?.Report($"Checking {n} citations against the pages"),
            checkProgress: (second, done, total) => progress?.Report($"{(second ? "Second check" : "First check")}: {done} of {total} pages"),
            repairing: n => progress?.Report($"Repairing {n} citations and checking them again"));

        var text = grounding.Fields.ToDictionary(f => f.Field, f => f.Text);
        file.Answer = text.GetValueOrDefault(WebReportFile.AnswerField, file.Answer);
        foreach (var section in file.Sections) section.Text = text.GetValueOrDefault(section.Field, section.Text);
        var cited = new SortedSet<int>(grounding.Fields.SelectMany(f => ThematicSynthesis.CitedIn(f.Text)).Where(n => n >= 1 && n <= count));
        audit.SourcesCited = cited.Count;
        foreach (var source in file.Sources.Where(s => !cited.Contains(s.Number)))
            audit.NotCited.Add(new UncitedSource(source.Number, withText.Contains(source.Number)
                ? "its findings are in a theme, but no sentence cites it after the citation check"
                : "its snapshot is missing or no longer matches its SHA-256, so no citation of it could be checked"));
        audit.InitialSupportSummary = grounding.Steps?.FirstSummary(grounding.BeforeRepair) ?? grounding.BeforeRepair;
        audit.SupportSummary = CitationSupportSummary.From(grounding.Checks, grounding.Removed.Count);
        audit.Repairs = grounding.Repairs;
        audit.RemovedCitations = grounding.Removed;
        audit.SenseChecks = grounding.Sense ?? new();
        audit.SupportChecks = grounding.Checks;
        file.Checks = audit.SupportSummary;
        file.Steps = grounding.Steps;
        return audit;
    }

    public static IReadOnlyList<GreyReference> References(WebReportFile file) => file.Sources.Select(s => new GreyReference(
        s.Number,
        MultivocalSearcher.AddressKey(s.Url),
        Producer: GreyProducer.Of(null, s.Url),
        Year: null,
        Title: s.Title.Length > 0 ? s.Title : s.Site,
        Site: s.Site,
        Url: s.Url,
        Kind: s.Kind,
        AccessedUtc: s.AccessedUtc,
        WaybackUrl: s.WaybackUrl.Length > 0 ? s.WaybackUrl : null)).ToList();

    private static WebSearchFile? LoadSearch(string folder)
    {
        string path = Path.Join(folder, WebSearcher.SearchFile);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<WebSearchFile>(File.ReadAllText(path), Json); }
        catch (JsonException) { return null; }
    }

    private static string? ReadText(string folder, WebPagesFile pages, WebReportSource source)
    {
        var snapshot = pages.Pages.FirstOrDefault(p => p.Url == source.Url);
        if (snapshot == null || snapshot.TextFile.Length == 0) return null;
        string path = Path.Join(folder, snapshot.TextFile);
        if (!File.Exists(path)) return null;
        byte[] bytes = File.ReadAllBytes(path);
        return Convert.ToHexString(SHA256.HashData(bytes)).Equals(source.TextSha256, StringComparison.OrdinalIgnoreCase) ? Encoding.UTF8.GetString(bytes) : null;
    }
}
