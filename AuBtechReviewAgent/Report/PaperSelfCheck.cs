using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace AuBtechReviewAgent;

// The self-check of a finished paper (Lau, 25 November 2026), and the shapes it reads and writes. An editor's review of
// a real run found faults a reader notices at once: numbers attached to the wrong count, a question with no answer, a
// missing discussion nobody mentions, a figure repeated in every section. Every finished run now checks its own paper
// in code, without a model call, after the report is complete, and records in self-check.json each check with a pass,
// note or fault, its evidence (part, field, sentence or value, and why) and a plain-English explanation of what it
// looks for. A note is worth a look; a fault is something a reader would notice as wrong. The checks change nothing in
// the paper; they are shown to the reader and the owner as they are.
//
// PaperCheckInput is everything the checks read, in one shape for every kind of review: the paper's parts, the counts
// made in code with the words that name them, themes (with the reason on file for a theme on one source), questions
// with their certainty, references, the citation check before and after repair and as the run page shows it (run
// 596541db showed 109 there and 113 in the report), the records per source from the ledger, the included secondary
// studies, and the reasons a source is not cited. A module fills it from its own files (the systematic review in
// SystematicSelfCheck); the checks never read a run folder. Each part has a kind, so each check knows which parts it
// reads: the concept map's text (#695) is read by check 5 only, and text written in code (limitations, the coverage
// line, the check summary) is read for references, not judged. The diagram's link check is counted before the cap on
// dashed links. A reference marked Web is a web page (a grey source of a multivocal review): it has no DOI and no venue
// to lack, so check 8 does not note them. A rapid brief (Brief) has no discussion, answers or closing parts, and its six
// PRISMA-RR items follow the thirteen checks as extra rows (PaperSelfCheck.PrismaRr.cs, #1443), as a living review's
// four PRISMA-LSR items do (PaperSelfCheck.PrismaLsr.cs, decision 0029).
public enum PaperPartKind
{
    Abstract,
    Introduction,
    Overview,
    Theme,
    Discussion,
    Answer,
    Limitations,
    Implications,
    FutureResearch,
    Conclusion,
    ConceptMap,
    CodeWritten,
}

public sealed record PaperPart(string Field, string Name, PaperPartKind Kind, string Text);

public sealed record PaperFact(string Label, int Value, params string[] Words);

public sealed record PaperMapLinks(int Total, int Reading, int Dropped)
{
    public bool MostlyReading => Total > 0 && Reading * 2 > Total;
}

public sealed record PaperTheme(string Name, IReadOnlyList<int> Sources, string? SingleSourceReason = null);

public sealed record PaperQuestion(string Id, string Question, string Answer, string? Certainty = null);

public sealed record PaperReference(int Number, string Text, int? Year, string? Venue, string? Doi, string? Title = null, int FieldsCompleted = 0,
    ReferenceRealityEntry? Reality = null, bool Web = false);

public sealed class PaperCheckInput
{
    public List<PaperPart> Parts { get; init; } = new();
    public List<PaperFact> Facts { get; init; } = new();

    public PaperMapLinks? MapLinks { get; init; }

    public string? MapShownAsList { get; init; }

    public string FactsText { get; init; } = "";
    public List<PaperTheme> Themes { get; init; } = new();
    public List<PaperQuestion> Questions { get; init; } = new();
    public bool AnswersInConclusion { get; init; }
    public List<PaperReference> References { get; init; } = new();

    public IReadOnlyList<SourceCountRow>? SourceCounts { get; init; }

    public IReadOnlyDictionary<int, string> SecondaryStudies { get; init; } = new Dictionary<int, string>();

    public string? SecondaryExcludedBy { get; init; }

    public List<int> Included { get; init; } = new();

    public Dictionary<int, string> NotCitedReasons { get; init; } = new();

    public CitationSupportSummary? CitationsFinal { get; init; }
    public CitationSupportSummary? CitationsInitial { get; init; }
    public int CitationsRemoved { get; init; }

    public CitationCheckSteps? CitationSteps { get; init; }

    public CitationSupportSummary? CitationsShown { get; init; }

    public bool Brief { get; init; }

    public IReadOnlyList<ChecklistRow>? PrismaRr { get; init; }

    public IReadOnlyList<ChecklistRow>? PrismaLsr { get; init; }

    public Dictionary<PaperPartKind, string> ExpectedParts { get; init; } = new()
    {
        [PaperPartKind.Discussion] = "discussion",
        [PaperPartKind.Limitations] = "limitations of the evidence",
        [PaperPartKind.Implications] = "implications",
        [PaperPartKind.FutureResearch] = "directions for future research",
        [PaperPartKind.Conclusion] = "conclusion",
    };

    public string Source { get; init; } = "study";
    public string Sources { get; init; } = "studies";

    public IEnumerable<PaperPart> Of(params PaperPartKind[] kinds) => Parts.Where(p => kinds.Contains(p.Kind));

    public IEnumerable<PaperPart> Written => Parts.Where(p => p.Kind is not (PaperPartKind.CodeWritten or PaperPartKind.ConceptMap));
}

public static class CheckOutcome
{
    public const string Pass = "pass";
    public const string Note = "note";
    public const string Fault = "fault";
}

public sealed record CheckEvidence(string Part, string Field, string Text, string Detail);

public sealed class PaperCheck
{
    public int Number { get; set; }
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Outcome { get; set; } = CheckOutcome.Pass;
    public string Summary { get; set; } = "";
    public string Explanation { get; set; } = "";
    public List<CheckEvidence> Evidence { get; set; } = new();
}

public sealed class PaperSelfCheckFile
{
    public const string FileName = "self-check.json";
    public int Version { get; set; } = 1;
    public string CheckedUtc { get; set; } = "";
    public int Passed { get; set; }
    public int Notes { get; set; }
    public int Faults { get; set; }
    public List<PaperCheck> Checks { get; set; } = new();

    [JsonIgnore] public string SummaryLine => PaperSelfCheck.SummaryLine(Passed, Notes, Faults);
}

public static partial class PaperSelfCheck
{
    public static PaperSelfCheckFile Run(PaperCheckInput input, DateTime? now = null)
    {
        var checks = new List<Func<PaperCheckInput, PaperCheck>>
        {
            NumbersCheck, AnswersCheck, PartsCheck, CitationLoadCheck, FiguresCheck, CoverageCheck, CitationCheckCheck, ReferencesCheck, TermsCheck, ReadabilityCheck, SynthesisCheck, ClaimStrengthCheck, EarlierReviewsCheck,
        };
        var results = checks.Select((check, i) =>
        {
            var r = check(input);
            r.Number = i + 1;
            return r;
        }).ToList();
        foreach (var extra in PrismaRrChecks(input.PrismaRr ?? new List<ChecklistRow>()).Concat(PrismaLsrChecks(input.PrismaLsr ?? new List<ChecklistRow>())))
        {
            extra.Number = results.Count + 1;
            results.Add(extra);
        }
        return new PaperSelfCheckFile
        {
            CheckedUtc = (now ?? DateTime.UtcNow).ToString("yyyy-MM-dd HH:mm:ss 'UTC'", System.Globalization.CultureInfo.InvariantCulture),
            Passed = results.Count(r => r.Outcome == CheckOutcome.Pass),
            Notes = results.Count(r => r.Outcome == CheckOutcome.Note),
            Faults = results.Count(r => r.Outcome == CheckOutcome.Fault),
            Checks = results,
        };
    }

    public static string SummaryLine(int passed, int notes, int faults)
    {
        var parts = new List<string> { $"{passed} {(passed == 1 ? "check" : "checks")} passed" };
        if (notes > 0) parts.Add($"{notes} {(notes == 1 ? "note" : "notes")}");
        if (faults > 0) parts.Add($"{faults} {(faults == 1 ? "fault" : "faults")}");
        return string.Join(", ", parts);
    }

    internal static string Worst(params string[] outcomes) =>
        outcomes.Contains(CheckOutcome.Fault) ? CheckOutcome.Fault : outcomes.Contains(CheckOutcome.Note) ? CheckOutcome.Note : CheckOutcome.Pass;

    internal static string Short(string text, int max = 220)
    {
        string t = (text ?? "").Trim();
        return t.Length <= max ? t : t[..(max - 3)].TrimEnd() + "...";
    }

    internal static string RefList(IEnumerable<int> refs)
    {
        var list = refs.Select(r => $"[{r}]").ToList();
        return list.Count <= 1 ? string.Join("", list) : string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1];
    }

    internal static string Plural(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}
