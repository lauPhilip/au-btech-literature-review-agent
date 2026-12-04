using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SpecMatrix = AuBtechReviewAgent.Components.Pages.SpecMatrix;

namespace AuBtechReviewAgent;

// The finished report as data: the same files the Review output page reads, put in the page's order. Nothing is
// written or asked of the model here; text is cleaned of its markers exactly as the page cleans it (ScrubAnchors).
public sealed partial class ReviewApi
{
    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };

    public ApiResult<ApiReviewReport> Report(Guid runId)
    {
        var header = _engine.LoadHeader(runId);
        if (header == null) return ApiProblems.NoRun();
        if (header.Module != ReviewMethod.SystematicKey) return ApiProblems.NotSystematic();
        var state = _engine.LoadState(runId);
        string stage = state?.Stats.ProcessingStage ?? PrismaReviewEngine.StageQueued;
        if (state == null || stage != PrismaReviewEngine.StageComplete) return ApiProblems.NotReady(stage);

        string folder = _engine.Store.FolderOf(runId);
        var report = Read<PrismaReport>(Path.Join(folder, "prisma-report.json"));
        if (report == null) return ApiProblems.NotReady(stage);
        // The reviewer's checked edits, as the page shows them.
        var edits = ReportEditLog.Load(folder);
        report = ReportEdits.Apply(report, edits);

        var references = ReferencesOf(state);
        var citations = CitationsOf(folder, edits, references);

        var sections = ReportOutline.Systematic(report)
            .Select(entry => new ApiReportSection(entry.Id, entry.Label, entry.Level, SectionText(entry.Id, report, state, references)))
            .ToList();

        return ApiResult<ApiReviewReport>.Ok(new ApiReviewReport(runId, SpecMatrix.ScrubAnchors(report.TitleItem),
            SpecMatrix.ScrubAnchors(report.AbstractItem), sections, citations, references, PrismaOf(state),
            state.RunSettings?.AppVersion ?? "", string.IsNullOrEmpty(report.ProtocolHash) ? state.ProtocolHash : report.ProtocolHash,
            state.ProtocolSha256, state.CompletedUtc, report.FutureResearchPoints, FlagsOf(report, sections)));
    }

    /// <summary>The instruction-like phrases in the title, the abstract and every section, by where they sit.</summary>
    private static IReadOnlyList<ApiTextFlag> FlagsOf(PrismaReport report, IEnumerable<ApiReportSection> sections) => ApiTextFlags.Of(
        new[] { ("title", (string?)SpecMatrix.ScrubAnchors(report.TitleItem)), ("abstract", SpecMatrix.ScrubAnchors(report.AbstractItem)) }
            .Concat(sections.Select(s => ($"sections.{s.Id}", (string?)s.Text))).ToArray());

    /// <summary>Every checked citation as the report lists it, with the reviewer's checked edits applied; the source link only for a web address.</summary>
    private static List<ApiReportCitation> CitationsOf(string folder, ReportEditLog edits, IReadOnlyList<ApiReportReference> references)
    {
        var links = references.GroupBy(r => r.Number).ToDictionary(g => g.Key, g => g.First().Link);
        return ReportEdits.Checks(ChecksOf(folder), edits)
            .Select(c =>
            {
                string? quote = c.QuoteVerified && !string.IsNullOrWhiteSpace(c.Quote) ? c.Quote : null;
                return new ApiReportCitation(c.Reference, c.Field, c.SentenceIndex, c.Sentence, c.Verdict, quote, c.QuoteVerified,
                    c.EvidenceBasis, c.Reason, links.GetValueOrDefault(c.Reference),
                    ApiTextFlags.Of(("sentence", c.Sentence), ("quote", quote), ("reason", c.Reason)));
            })
            .ToList();
    }

    /// <summary>The text of one section, from the fields the page shows in it, in the page's order.</summary>
    private static string SectionText(string id, PrismaReport r, ReviewState state, IReadOnlyList<ApiReportReference> references)
    {
        for (int k = 0; k < r.SynthesisSections.Count; k++)
            if (id == ReportOutline.ThemeId(k)) return Join(r.SynthesisSections[k].Text);
        var questions = state.ResearchQuestions ?? new List<string>();
        return id switch
        {
            ReportOutline.AbstractId => Join(r.AbstractItem),
            ReportOutline.IntroductionId => Join(new[] { r.RationaleItem, r.ObjectivesItem }
                .Concat(questions.Select((q, i) => $"RQ{i + 1}. {q}")).ToArray()),
            ReportOutline.MethodologyId => Join(r.EligibilityItem, r.SourcesItem, r.SearchStrategyItem, r.SelectionProcessItem,
                r.BiasAssessmentItem, r.SynthesisMethodsItem,
                SwimFacts.MethodsText(state.ThematicSynthesis, r, state.SynthesizedRecords.Count,
                    SystematicCertainty.Assess(r, state.ThematicSynthesis, state.Extractions) != null),
                r.CitationCheckSummary),
            ReportOutline.ResultsId => Join(r.SynthesisResultsItem, r.CoverageSummary),
            ReportOutline.DiscussionId => Join(r.DiscussionItem, r.EvidenceLimitationsItem, r.ReviewLimitationsItem,
                r.ImplicationsItem, r.FutureResearchItem),
            ReportOutline.ConclusionId => Join(new[] { r.ConclusionAnswersQuestions // issue #987: the certainty sentence, as the page prints it
                    ? EvidenceCertainty.AfterConclusion(r.ConclusionItem, SystematicCertainty.Assess(r, state.ThematicSynthesis, state.Extractions)) : r.ConclusionItem }
                .Concat(r.ResearchAnswers.Select(a => $"RQ{a.Number}. {a.Question}\n{a.Answer}")).ToArray()),
            ReportOutline.DeclarationsId => Join(PaperDeclarations.Funding(SpecMatrix.ScrubAnchors(r.SupportItem ?? "")), r.AvailabilityItem, r.ProtocolItem),
            ReportOutline.ReferencesId => string.Join("\n", references.Select(x => $"[{x.Number}] {x.Citation}")),
            // The included studies and the appendix are tables on the page: their data is in references and prisma.
            _ => "",
        };
    }

    private static string Join(params string?[] parts) => string.Join("\n\n",
        parts.Select(p => SpecMatrix.ScrubAnchors(p ?? "")).Where(p => p.Length > 0));

    /// <summary>The included studies in reference order, as the page numbers them, with a link only to a web address.</summary>
    private static List<ApiReportReference> ReferencesOf(ReviewState state) => state.SynthesizedRecords
        .OrderBy(r => r.ReferenceNumber)
        .Select((r, i) =>
        {
            string? doi = PrismaReviewEngine.NormalizeDoi(r.Doi);
            string? link = doi != null ? "https://doi.org/" + doi : PrismaReviewEngine.IsWebAddress(r.Url) ? r.Url : null;
            return new ApiReportReference(r.ReferenceNumber > 0 ? r.ReferenceNumber : i + 1, r.ApaCitation.Trim().TrimEnd('.'), doi, link);
        })
        .ToList();

    private static List<CitationSupportResult> ChecksOf(string folder)
    {
        string path = Path.Join(folder, "citation-audit.json");
        if (!File.Exists(path)) return new();
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.TryGetProperty("SupportChecks", out var checks)
                ? checks.Deserialize<List<CitationSupportResult>>(ReadOptions) ?? new()
                : new();
        }
        catch (Exception ex) when (ex is JsonException or IOException) { return new(); }
    }

    private static T? Read<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path), ReadOptions); }
        catch (Exception ex) when (ex is JsonException or IOException) { return null; }
    }

    private static ApiPrismaCounts PrismaOf(ReviewState state)
    {
        var c = PrismaFlowCounts.From(state);
        return new ApiPrismaCounts(c.Identified, c.IdentifiedBySource.Select(s => new ApiSourceCount(s.Source, s.Count)).ToList(),
            c.IdentifiedViaCitations, c.DuplicatesRemoved, c.OutsideDateRange, c.CappedBeyondMax, c.Screened, c.ScreeningErrors,
            c.ExcludedPeerReview, c.ExcludedAtScreening, c.ExcludedByReason.Select(r => new ApiReasonCount(r.Reason, r.Count)).ToList(),
            c.Included, c.FullTextRetrieved, c.AbstractOnly);
    }
}
