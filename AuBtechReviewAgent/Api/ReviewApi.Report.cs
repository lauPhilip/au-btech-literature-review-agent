using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SpecMatrix = AuBtechReviewAgent.Components.Pages.SpecMatrix;

namespace AuBtechReviewAgent;

// The finished report as data: the same files the Review output page reads, put in the page's order, with the reviewer's
// checked edits applied as the page shows them. Nothing is written or asked of the model here; text is cleaned of its
// markers exactly as the page cleans it (ScrubAnchors). The conclusion has the certainty sentence as the page prints it
// (issue #987). The included studies and the appendix are tables on the page, so their text is empty here: their data
// is in references and prisma. A reference or a citation links only to a DOI or a web address.
// Section 4 has no text of its own: the overview (4.1) holds the synthesis results and the coverage, each theme its
// text, and the answers subsection, when the paper has one, each full answer (issues #1233, #1267).
public sealed partial class ReviewApi
{
    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };

    public ApiResult<ApiReviewReport> Report(Guid runId)
    {
        var header = _engine.LoadHeader(runId);
        if (header == null) return ApiProblems.NoRun();
        if (header.Module != ReviewMethod.SystematicKey) return ApiProblems.NotSystematic();
        var state = _engine.LoadState(runId);
        string stage = state?.Stats.ProcessingStage ?? RunStages.StageQueued;
        if (state == null || stage != RunStages.StageComplete) return ApiProblems.NotReady(stage);

        string folder = _engine.Store.FolderOf(runId);
        var report = Read<PrismaReport>(Path.Join(folder, "prisma-report.json"));
        if (report == null) return ApiProblems.NotReady(stage);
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

    private static IReadOnlyList<ApiTextFlag> FlagsOf(PrismaReport report, IEnumerable<ApiReportSection> sections) => ApiTextFlags.Of(
        new (string Where, string? Text)[] { ("title", SpecMatrix.ScrubAnchors(report.TitleItem)), ("abstract", SpecMatrix.ScrubAnchors(report.AbstractItem)) }
            .Concat(sections.Select<ApiReportSection, (string Where, string? Text)>(s => ($"sections.{s.Id}", s.Text))).ToArray());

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
            ReportOutline.OverviewId => Join(r.SynthesisResultsItem, r.CoverageSummary),
            ReportOutline.AnswersId => Join(ReportOutline.ResultsAnswers(r).Select(a => $"RQ{a.Number}. {a.Question}\n{a.Answer}").ToArray()),
            ReportOutline.DiscussionId => Join(r.DiscussionItem, r.EvidenceLimitationsItem, r.ReviewLimitationsItem,
                r.ImplicationsItem, r.FutureResearchItem),
            ReportOutline.ConclusionId => Join(new[] { r.ConclusionAnswersQuestions
                    ? EvidenceCertainty.AfterConclusion(r.ConclusionItem, SystematicCertainty.Assess(r, state.ThematicSynthesis, state.Extractions)) : r.ConclusionItem }
                .Concat(r.ResearchAnswers.Select(a => $"RQ{a.Number}. {a.Question}\n{a.Answer}")).ToArray()),
            ReportOutline.DeclarationsId => Join(PaperDeclarations.Funding(SpecMatrix.ScrubAnchors(r.SupportItem ?? "")), r.AvailabilityItem, r.ProtocolItem),
            ReportOutline.ReferencesId => string.Join("\n", references.Select(x => $"[{x.Number}] {x.Citation}")),
            _ => "",
        };
    }

    private static string Join(params string?[] parts) => string.Join("\n\n",
        parts.Select(p => SpecMatrix.ScrubAnchors(p ?? "")).Where(p => p.Length > 0));

    private static List<ApiReportReference> ReferencesOf(ReviewState state) => state.SynthesizedRecords
        .OrderBy(r => r.ReferenceNumber)
        .Select((r, i) =>
        {
            string? doi = Doi.Normalize(r.Doi);
            string? link = doi != null ? "https://doi.org/" + doi : WebAddress.IsHttp(r.Url) ? r.Url : null;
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
