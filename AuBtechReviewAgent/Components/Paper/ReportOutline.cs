using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The sections of a review's report page (the systematic review's, and the grey literature review's paper), in the
// order the page shows them, for its contents list (Components/Paper/ReportContents.razor), and the filters of its
// citation-check panel. The page gives each section the id listed here, so the list and the page cannot drift apart.
// An OutlineEntry is one line of the list: the section's id, its label and its level (1 or 2). A systematic report has
// the overview of the synthesis as 4.1 (OverviewId, issue #1267) and each theme under section 4, numbered 4.2 on; declarations are section 7 with a conclusion and 6 without (older runs).
// A multivocal paper has each result under section 4, numbered 4.1 on ("RQ1: heading" for a written theme), then the
// conclusion as section 6 when it has one (issue #461), with the systematic report's id, and the declarations. It has
// no summary for practitioners (decided 9 December 2026), and ends with the appendix, as the systematic report does (#1445).
// When the conclusion answers the questions as prose, the results close with the full cited answers, as main.tex does
// (issues #1147, #1233): AnswersId, numbered after the last theme.
// The self-check table sits under the citation summary and the Done card links to it. The appendix table of the
// diagram's boxes that cite a study (issue #738) is Table A.2, or A.4 when the run has extracted data, and a line under
// the figure points to it. The panel's filters are all, flagged (partly or not supported) and abstract only (the
// verdict "not enough text to check", or any check that saw only the abstract), each listed in reading order
// (CitationView.FieldRank). A rapid run's brief (decision 0021, #1443) has its own list (Brief): the summary, scope, method
// box, findings with a line per theme, evidence table, gaps, limitations and declarations, then the full method and the
// included studies, which a paper keeps in its appendix, before the references. A living review's list adds "Changes in this version" after the abstract.
public sealed record OutlineEntry(string Id, string Label, int Level);

public static class ReportOutline
{
    public const string AbstractId = "abstract";
    public const string LivingChangesId = "living-changes";
    public const string IntroductionId = "s1";
    public const string MethodologyId = "s2";
    public const string StudiesId = "s3";
    public const string ResultsId = "s4";
    public const string DiscussionId = "s5";
    public const string ConclusionId = "s6";
    public const string DeclarationsId = "declarations";
    public const string ReferencesId = "references";
    public const string AppendixId = "appendix";
    public const string SelfCheckId = "self-check";

    public const string CitedBoxesId = "cited-boxes";

    public static string CitedBoxesTable(bool hasExtractions) => hasExtractions ? "Table A.4" : "Table A.2";

    public static IReadOnlyList<int> CitedBoxes(ReviewArtifact? artifact) =>
        artifact is { Error: null, IsDiagram: true }
            ? Enumerable.Range(0, artifact.Nodes.Count).Where(k => CitationSupportChecker.ReferencesIn(artifact.Nodes[k].Label).Count > 0).ToList()
            : Array.Empty<int>();

    public const string OverviewId = "s4-1";

    public static string ThemeId(int index) => $"s4-{index + 2}";

    public const string AnswersId = "s4-answers";

    public static IReadOnlyList<ResearchAnswer> ResultsAnswers(PrismaReport report) =>
        report.ConclusionAnswersQuestions && HasConclusion(report)
            ? (report.ResearchAnswers ?? new List<ResearchAnswer>()).Where(a => !string.IsNullOrWhiteSpace(a.Answer)).ToList()
            : Array.Empty<ResearchAnswer>();

    public static string AnswersNumber(PrismaReport report) => $"4.{report.SynthesisSections.Count + 2}";

    public static int DeclarationsNumber(PrismaReport report) => HasConclusion(report) ? 7 : 6;

    public static bool HasConclusion(PrismaReport report) => !string.IsNullOrWhiteSpace(report.ConclusionItem);

    public static List<OutlineEntry> Systematic(PrismaReport report, bool living = false)
    {
        var list = new List<OutlineEntry>
        {
            new(AbstractId, "Abstract", 1),
            new(LivingChangesId, LivingPaperText.ChangesHeading, 1),
            new(IntroductionId, "1 Introduction", 1),
            new(MethodologyId, "2 Methodology", 1),
            new(StudiesId, "3 Included studies", 1),
            new(ResultsId, "4 Results and synthesis", 1),
            new(OverviewId, "4.1 Overview of the synthesis", 2),
        };
        if (!living) list.RemoveAt(1);
        for (int k = 0; k < report.SynthesisSections.Count; k++)
        {
            string heading = report.SynthesisSections[k].Heading?.Trim() ?? "";
            list.Add(new(ThemeId(k), $"4.{k + 2} {(heading.Length == 0 ? "Theme " + (k + 1) : heading)}", 2));
        }
        if (ResultsAnswers(report).Count > 0) list.Add(new(AnswersId, $"{AnswersNumber(report)} Answers to the research questions", 2));
        list.Add(new(DiscussionId, "5 Discussion", 1));
        if (HasConclusion(report)) list.Add(new(ConclusionId, "6 Conclusion", 1));
        list.Add(new(DeclarationsId, $"{DeclarationsNumber(report)} Declarations", 1));
        list.Add(new(ReferencesId, "References", 1));
        list.Add(new(AppendixId, "Appendix", 1));
        return list;
    }

    public static string ResultId(int index) => $"s4-{index + 1}";

    public static int DeclarationsNumber(MultivocalPaperFile paper) => string.IsNullOrWhiteSpace(paper.Conclusion) ? 6 : 7;

    public static string ResultHeading(PaperResult result) =>
        result.Kind == "theme" && !string.IsNullOrWhiteSpace(result.Question) ? $"{result.Question}: {result.Heading}" : result.Heading;

    public static List<OutlineEntry> Multivocal(MultivocalPaperFile paper)
    {
        var list = new List<OutlineEntry>
        {
            new(AbstractId, "Abstract", 1),
            new(IntroductionId, "1 Introduction", 1),
            new(MethodologyId, "2 Method", 1),
            new(StudiesId, "3 Data and the flow of sources", 1),
            new(ResultsId, "4 Results", 1),
        };
        for (int k = 0; k < paper.Results.Count; k++)
        {
            string heading = ResultHeading(paper.Results[k]).Trim();
            list.Add(new(ResultId(k), $"4.{k + 1} {(heading.Length == 0 ? "Result " + (k + 1) : heading)}", 2));
        }
        list.Add(new(DiscussionId, "5 Discussion", 1));
        if (!string.IsNullOrWhiteSpace(paper.Conclusion)) list.Add(new(ConclusionId, "6 Conclusion", 1));
        list.Add(new(DeclarationsId, $"{DeclarationsNumber(paper)} Declarations", 1));
        list.Add(new(ReferencesId, "References", 1));
        list.Add(new(AppendixId, "Appendix", 1));
        return list;
    }

    public const string ScopeId = "brief-scope";
    public const string MethodBoxId = "brief-method";
    public const string EvidenceId = "brief-evidence";
    public const string GapsId = "brief-gaps";
    public const int BriefDeclarations = 7;

    public static List<OutlineEntry> Brief(PrismaReport report)
    {
        var list = new List<OutlineEntry>
        {
            new(AbstractId, PaperLatex.BriefSummaryName, 1),
            new(ScopeId, "1 " + PaperLatex.ScopeHeading, 1),
            new(MethodBoxId, "2 " + RapidShortcutText.Heading, 1),
            new(ResultsId, "3 " + PaperLatex.FindingsHeading, 1),
        };
        for (int k = 0; k < report.SynthesisSections.Count; k++)
        {
            string heading = report.SynthesisSections[k].Heading?.Trim() ?? "";
            list.Add(new(ThemeId(k), $"3.{k + 1} {(heading.Length == 0 ? "Theme " + (k + 1) : heading)}", 2));
        }
        list.Add(new(EvidenceId, "4 " + PaperLatex.EvidenceHeading, 1));
        list.Add(new(GapsId, "5 " + RapidBriefText.GapsHeading, 1));
        list.Add(new(DiscussionId, "6 Limitations", 1));
        list.Add(new(DeclarationsId, $"{BriefDeclarations} Declarations", 1));
        list.Add(new(MethodologyId, $"{BriefDeclarations + 1} {PaperLatex.FullMethodHeading}", 1));
        list.Add(new(StudiesId, $"{BriefDeclarations + 2} Included studies", 1));
        list.Add(new(ReferencesId, "References", 1));
        list.Add(new(AppendixId, "Appendix", 1));
        return list;
    }

    public const string All = "all";
    public const string Flagged = "flagged";
    public const string AbstractOnly = "abstract";

    public static readonly IReadOnlyList<(string Key, string Label)> Filters = new[]
    {
        (All, "All"),
        (Flagged, "Flagged"),
        (AbstractOnly, "Abstract only"),
    };

    public static bool Matches(CitationSupportResult check, string filter) => filter switch
    {
        Flagged => check.Verdict is CitationSupportChecker.Partial or CitationSupportChecker.NotSupported,
        AbstractOnly => check.Verdict == CitationSupportChecker.InsufficientEvidence
            || string.Equals(check.EvidenceBasis, "abstract only", StringComparison.OrdinalIgnoreCase),
        _ => true,
    };

    public static List<CitationSupportResult> InOrder(IEnumerable<CitationSupportResult> checks, string filter, Func<string, int> rank) => checks
        .Where(c => Matches(c, filter))
        .OrderBy(c => rank(c.Field)).ThenBy(c => c.SentenceIndex).ThenBy(c => c.Reference).ToList();

    public static string NextLabel(string filter) => filter switch
    {
        Flagged => "Next flagged citation",
        AbstractOnly => "Next abstract-only citation",
        _ => "Next citation",
    };
}
