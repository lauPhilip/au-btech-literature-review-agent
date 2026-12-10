using System;
using System.Collections.Generic;

namespace AuBtechReviewAgent;

// The shapes of the certainty rating, kept in certainty.json with the method, the rule's thresholds and every answer's
// rating. A CertaintySource is one source behind an answer as the rule sees it; a module fills it from its own
// appraisal (the systematic review from the extraction and MMAT in SystematicCertainty; a multivocal review can map its
// quality tiers onto the same flags later). Empirical means the source collects or analyses data; it fails its
// appraisal when it fails more than the rule's share of the criteria it was appraised on ("can't tell" counts as
// not met, #1168); Questions names the question ids its codes bear on, or is null; and Secondary marks a review of other
// studies (SecondaryStudy) in the table's Studies column (issue #988). An answer comes with the sources it cites and
// the themes mapped to its question; NotRated says why an answer gets no rating (no evidence bears on the question),
// and Contested lists the sources two independent codings disagree on, null when the run has no second coding, so
// coherence cannot be rated.
//
// The levels are GRADE's: high, moderate, low and very low. The thresholds sit in one place so a reader sees exactly
// what lowered a rating: the share of affected sources that makes a domain a serious concern, the fewest sources before
// the adequacy of data is a concern, the share of empirical sources at which the rating starts at moderate rather than
// low (all empirical starts at high), the share of failed criteria that fails a source, and the levels lowered for each
// concern. A domain records its concern ("no serious concern", "serious concern" or "not assessed"), why, and the
// sources it names. The printed phrase reads like "(low certainty: 3 studies, two read from the abstract only)". The
// words of the certainty text come from the review's profile; the systematic review's are the defaults.
public sealed record CertaintySource(int Reference, bool Empirical, bool AbstractOnly, bool FailsAppraisal, IReadOnlyCollection<string>? Questions, bool Secondary = false, bool DesignRead = true);

public sealed record CertaintyTheme(string Id, string Name, IReadOnlyList<int> Sources);

public sealed record CertaintyQuestion(int Number, string Id, string Question, string Answer, IReadOnlyList<int> Cited,
    IReadOnlyList<CertaintyTheme> Themes, string? NotRated = null, IReadOnlyList<int>? Contested = null);

public enum CertaintyLevel { VeryLow = 1, Low = 2, Moderate = 3, High = 4 }

public sealed class CertaintyRule
{
    public double ConcernShare { get; init; } = 0.5;

    public int FewestSources { get; init; } = 2;

    public int FewSources { get; init; } = 1;

    public double HighStartShare { get; init; } = 0.9;

    public double ModerateStartShare { get; init; } = 0.5;

    public double FailShare { get; init; } = 0.5;

    public int LevelsPerConcern { get; init; } = 1;

    public static CertaintyRule Default { get; } = new();
}

public sealed class CertaintyDomain
{
    public string Domain { get; init; } = "";
    public string Concern { get; init; } = "";
    public string Reason { get; init; } = "";
    public List<int> Sources { get; init; } = new();
}

public sealed class SensitivityCheck
{
    public string LeavesOut { get; init; } = "";
    public List<int> Removed { get; init; } = new();
    public List<int> Remaining { get; init; } = new();

    public List<string> ThemesWithout { get; init; } = new();
}

public sealed class CertaintyAssessment
{
    public int Number { get; init; }
    public string Question { get; init; } = "";

    public string AnswerInBrief { get; init; } = "";
    public List<int> Sources { get; init; } = new();

    public List<int> Secondary { get; init; } = new();

    public string? Start { get; init; }
    public string? StartReason { get; init; }

    public List<int>? NotEmpirical { get; init; }
    public List<CertaintyDomain> Domains { get; init; } = new();
    public string? Overall { get; init; }

    public string? NotRated { get; init; }

    public string Phrase { get; init; } = "";
    public List<SensitivityCheck> Sensitivity { get; init; } = new();
    public string SensitivitySentence { get; init; } = "";
}

public sealed class CertaintyFile
{
    public string Method { get; init; } = "";
    public CertaintyRule Rule { get; init; } = CertaintyRule.Default;
    public List<CertaintyAssessment> Answers { get; init; } = new();

    public const string FileName = "certainty.json";
}

public sealed record CertaintyWords(string Source = "study", string Sources = "studies", string Appraisal = "MMAT")
{
    public static CertaintyWords Systematic { get; } = new();
}
