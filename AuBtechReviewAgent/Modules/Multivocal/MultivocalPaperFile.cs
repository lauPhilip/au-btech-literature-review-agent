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

// The written paper of a multivocal run (mlr-paper.json) and its citation check (citation-audit.json, with the same
// parts as the systematic review's). The paper file holds the title, abstract, rationale and objectives, the results in
// question order, the answer to each research question (empty before #461), the discussion, the parts after it (Garousi
// et al. 2019: threats to validity, implications for practitioners and researchers) and the conclusion (empty when they
// could not be written), the summary for practitioners, the outline, the coverage of each theme, the peer review, the
// style pass, what did not go as planned while writing, and the check's counts after the repair (null before the
// check). The method, the data section, the answers in code, the theme notes and the references are not stored: they
// are written in code from the run's files whenever the paper is shown (MultivocalPaperParts, GreyReferences). Property
// names are the files' JSON names and must not change.
//
// A part of the results is "theme" (written by the model from the theme's evidence, then checked), "code" (counted in
// code) or "unwritten" (a theme whose section the model could not write, said in code with what the theme rests on);
// the citation check names it by its field ("synthesis-2", or "answer-RQ2" for an answer in code). An answer (#461) is
// "written" by the model with the discussion and checked like it, or "code" for a question answered by counting, one no
// source bears on, or one whose answer could not be written. The file names the model of the citation checks when it
// was not the paper's (Llm:FastModel), and the version of TraceableAI that wrote the paper, which the declarations name
// rather than the version of the server that shows it (#468); a run written before it was recorded takes the version in
// its run-metrics.json or llm-calls.json when it is loaded, or none.
public sealed class PaperResult
{
    public string Question { get; set; } = "";
    public string QuestionText { get; set; } = "";

    public string Kind { get; set; } = "theme";

    public string Field { get; set; } = "";
    public string Heading { get; set; } = "";
    public string Text { get; set; } = "";

    public string? Note { get; set; }
}

public sealed class QuestionAnswer
{
    public string Question { get; set; } = "";
    public string QuestionText { get; set; } = "";
    public string Kind { get; set; } = "code";
    public string Text { get; set; } = "";

    public string Field => $"rq-answer-{Question}";
}

public sealed class MultivocalPaperFile
{
    public Guid RunId { get; set; }
    public DateTime WrittenUtc { get; set; }
    public string Model { get; set; } = "";
    public string Title { get; set; } = "";
    public string Abstract { get; set; } = "";
    public string Rationale { get; set; } = "";
    public string Objectives { get; set; } = "";
    public List<PaperResult> Results { get; set; } = new();
    public string Discussion { get; set; } = "";

    public List<QuestionAnswer> Answers { get; set; } = new();

    public string Limitations { get; set; } = "";
    public string Implications { get; set; } = "";
    public string FutureResearch { get; set; } = "";
    public string Conclusion { get; set; } = "";
    public string? SummaryLead { get; set; }
    public List<string> SummaryItems { get; set; } = new();
    public List<ThemeCoverage> Coverage { get; set; } = new();
    public PeerReviewLog? PeerReview { get; set; }
    public List<StyleDeltaLog> Style { get; set; } = new();

    public List<string> Notes { get; set; } = new();

    public DateTime? CheckedUtc { get; set; }
    public CitationSupportSummary? Checks { get; set; }

    public string? CheckModel { get; set; }

    public string? AppVersion { get; set; }
}

public sealed record UncitedSource(int Reference, string Reason);

public sealed class MultivocalCitationAudit
{
    public int ReferenceListSize { get; set; }
    public int InvalidMarkersStripped { get; set; }
    public List<StrippedCitation> Details { get; set; } = new();
    public CitationSupportSummary? InitialSupportSummary { get; set; }
    public CitationSupportSummary? SupportSummary { get; set; }
    public List<CitationRepair> Repairs { get; set; } = new();
    public List<RemovedCitation> RemovedCitations { get; set; } = new();
    public List<RepairSenseCheck> SenseChecks { get; set; } = new();
    public int SourcesCited { get; set; }
    public List<FormattingChange> FormattingChanges { get; set; } = new();
    public List<UncitedSource> NotCited { get; set; } = new();
    public List<CitationSupportResult> SupportChecks { get; set; } = new();
}
