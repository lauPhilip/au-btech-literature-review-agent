using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The settings and the record of the thematic synthesis. SynthesisOptions is bound from the "Synthesis" section of
// appsettings.json: coding the studies with one subsection per theme (when off, or when coding fails, the synthesis is
// written in one pass), the studies per coding call, a second independent assignment of studies to themes compared with
// Cohen's kappa, the repair of cited sentences the support check judged not or partly supported, and a second check of
// those citations with more excerpts.
//
// The ThematicCodebook class and the types it holds are written to thematic-codebook.json and the ledger, so their
// names and attributes are a file format and do not change. A code is a short label for what a study found, anchored to
// verified finding ids ("F3.1") or, for a study without verified findings, a verbatim quote; its anchor is "verified
// finding", "verified quote" or "unanchored" (the evidence could not be confirmed in code). Optional fields are null
// and not written when they do not apply: the research questions a code or theme bears on ("RQ1", checked in code),
// whether a coding answer was reused from the cache and checked again, and whether a study got a code, or was left out
// again, on the second look with the research questions in view (issue #1011). A theme's studies are derived in code,
// and a theme of one study gives the codebook's reason (issue #447). A research question no code bears on is answered
// in code with the codebook's reason. A reason is written for use after a colon inside a sentence ("not coded: included
// at screening, ..."): lowercased first letter, unless the first word is an acronym or a code such as "RQ2" or "LLMs",
// and no closing full stop.
//
// The coverage of each theme subsection records which of its studies are cited before and after the fill pass, what
// code decided about its shape (issue #464: send-backs for a list of sources, revisions of repeated claims), and the
// sources its writer left out because they bear on the theme only indirectly, with the writer's reason (issue #675).
// The record also holds the included studies cited nowhere, with the reason, and what code changed in the written text,
// such as limitations merged into one paragraph.
public class SynthesisOptions
{
    public bool ThematicSynthesis { get; set; } = true;

    public bool DualCoding { get; set; } = true;

    public bool RepairCitations { get; set; } = true;

    public bool SecondCitationCheck { get; set; } = true;

    public int MaxThemes { get; set; } = 8;

    public int CodingBatchSize { get; set; } = 6;
}

public class ThematicCode
{
    public string Id { get; set; } = "";
    public int Reference { get; set; }
    public string Label { get; set; } = "";

    public List<string> FindingIds { get; set; } = new();

    public string Quote { get; set; } = "";

    public string Anchor { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Questions { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? FromCache { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? SecondLook { get; set; }
}

public class SynthesisReuse
{
    public int CodingAnswers { get; set; }
    public int CodingAnswersReused { get; set; }
    public bool CodebookReused { get; set; }
}

public class Theme
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public List<string> CodeIds { get; set; } = new();

    public List<int> Studies { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Questions { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SingleStudyReason { get; set; }
}

public record UncodedStudy(int Reference, string Reason)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? SecondLook { get; init; }

    public string ReasonInSentence()
    {
        string r = Reason.Trim().TrimEnd('.');
        return r.Length > 1 && char.IsUpper(r[0]) && char.IsLower(r[1]) ? char.ToLowerInvariant(r[0]) + r[1..] : r;
    }
}

public record UnansweredQuestion(string Question, string Reason);

public class ThemeCoverage
{
    public string ThemeId { get; set; } = "";
    public string Field { get; set; } = "";
    public List<int> Studies { get; set; } = new();
    public List<int> CitedAfterWriting { get; set; } = new();
    public List<int> CitedFinal { get; set; } = new();
    public List<int> NotCited { get; set; } = new();
    public string FillPass { get; set; } = "not needed";

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? WritingNotes { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<UncodedStudy>? LeftOut { get; set; }

    public static string? LeftOutReason(IEnumerable<ThemeCoverage>? coverage, int reference, Func<string, string> themeName) =>
        (coverage ?? Enumerable.Empty<ThemeCoverage>())
            .SelectMany(c => (c.LeftOut ?? new()).Where(l => l.Reference == reference).Select(l => (c.ThemeId, l.Reason)))
            .Select(x => $"left out of \"{themeName(x.ThemeId)}\" by the writer of that theme, because it bears on the theme only indirectly: {x.Reason.Trim().TrimEnd('.')}")
            .FirstOrDefault();
}

public class SecondCoding
{
    public double? Kappa { get; set; }
    public int CellsCompared { get; set; }
    public int Agreements { get; set; }
    public List<string> Disagreements { get; set; } = new();
    public string? Error { get; set; }
}

public class ThematicCodebook
{
    public string Method { get; set; } = "Thematic synthesis (Thomas & Harden, 2008): codes from verified findings, grouped into descriptive themes, one subsection per theme.";
    public List<ThematicCode> Codes { get; set; } = new();
    public List<Theme> Themes { get; set; } = new();
    public List<UncodedStudy> Uncoded { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<UnansweredQuestion>? Unanswered { get; set; }
    public List<ThemeCoverage> Coverage { get; set; } = new();
    public SecondCoding? SecondCoding { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SynthesisReuse? Reuse { get; set; }

    public List<UncodedStudy> NotCited { get; set; } = new();
    public string? FallbackReason { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? WritingNotes { get; set; }

    [JsonIgnore] public IEnumerable<int> CodedStudies => Themes.SelectMany(t => t.Studies).Distinct().OrderBy(r => r);
}
