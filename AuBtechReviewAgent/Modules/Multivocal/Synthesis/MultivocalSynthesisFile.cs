namespace AuBtechReviewAgent;

// The synthesis of a multivocal run (multivocal-synthesis.json, in the run archive). A finding is an extracted value of
// one source with the quote from its kept page, never the live page; its id "F3.2" is the second finding of the third
// source, and its labels (kind, "grey" or "formal", outlet tier 1, 2 or 3 of Table 7, where the 1st tier scores 1 point
// on item 8.1, and quality points) are decided in code, so the synthesis can say what kind of evidence a theme rests
// on. A theme's evidence is decided in code from its findings: "grey and formal literature", "formal literature only",
// "grey literature only" or "3rd-tier grey literature only".
//
// A tension is two findings from different sources that disagree, as the model read them. It is cited when it rests on
// two findings checked to be example quotes of their values from two sources (issue #463); an uncited tension is the
// model's reading of two values, with no citation and no pool label, and the paper and the report say so after it.
// Where a tension lies, when the question has formal findings, is decided in code from the two findings' pools: between
// the art and the practice, "within the state of the art" or "within the state of the practice"; it is null and left
// out in a grey literature review.
//
// The file also keeps the research questions with no finding, which the review cannot answer from these sources; a note
// per question, such as that no formal source has been searched yet; the findings whose value is the map's "Other",
// listed in code and not themed, as a sign that the map may need a new value (G12: the map is refined iteratively); the
// values the support check left out, with their quote and why (as the systematic review checks a citation); and per
// research question the agreement of a second, independent placement of the values with the first, with why (part of)
// it could not be done.
public sealed class SynthesisFinding
{
    public string Id { get; set; } = "";
    public string Question { get; set; } = "";
    public string Attribute { get; set; } = "";
    public string Value { get; set; } = "";
    public string Quote { get; set; } = "";
    public string Address { get; set; } = "";
    public string Title { get; set; } = "";
    public string Kind { get; set; } = "";

    public string Literature { get; set; } = "grey";

    public int Tier { get; set; }
    public double QualityPoints { get; set; }

    public string EvidenceBasis { get; set; } = "page text";
}

public sealed class SynthesisTension
{
    public string FindingA { get; set; } = "";
    public string FindingB { get; set; } = "";
    public string Description { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Between { get; set; }

    public const string ArtAgainstPractice = "the state of the art against the state of the practice";

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsCited => FindingA.Length > 0 && FindingB.Length > 0;

    public const string UncitedNote = "No two quotes were found that state it, so no source is cited.";
}

public sealed class SynthesisTheme
{
    public string Question { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public List<string> Findings { get; set; } = new();
    public List<SynthesisTension> Tensions { get; set; } = new();

    public int Sources { get; set; }
    public int GreySources { get; set; }
    public int FormalSources { get; set; }
    public int FirstTier { get; set; }
    public int SecondTier { get; set; }
    public int ThirdTier { get; set; }
    public double MeanQuality { get; set; }

    public string EvidenceLabel { get; set; } = "";
}

public sealed class UnassignedFinding
{
    public string Finding { get; set; } = "";
    public string Reason { get; set; } = "";
}

public sealed class MultivocalSynthesisFile
{
    public Guid RunId { get; set; }
    public DateTime SynthesisedUtc { get; set; }
    public string PromptVersion { get; set; } = "";
    public string Model { get; set; } = "";
    public List<SynthesisFinding> Findings { get; set; } = new();
    public List<SynthesisTheme> Themes { get; set; } = new();
    public List<UnassignedFinding> Unassigned { get; set; } = new();

    public string EvidenceBasis { get; set; } = "page text";

    public List<string> Unanswered { get; set; } = new();

    public List<string> Notes { get; set; } = new();

    public List<NotCodedValue> NotCoded { get; set; } = new();

    public List<UnsupportedValue> Unsupported { get; set; } = new();

    public List<PlacementAgreement> SecondPlacements { get; set; } = new();
}

public sealed class PlacementAgreement
{
    public string Question { get; set; } = "";
    public double? Kappa { get; set; }
    public int CellsCompared { get; set; }
    public int Agreements { get; set; }
    public List<string> Disagreements { get; set; } = new();

    public string? Error { get; set; }
}

public sealed class UnsupportedValue
{
    public string Finding { get; set; } = "";
    public string Attribute { get; set; } = "";
    public string Value { get; set; } = "";
    public string Quote { get; set; } = "";
    public string Reason { get; set; } = "";
}

public sealed class NotCodedValue
{
    public string Question { get; set; } = "";
    public string Attribute { get; set; } = "";
    public List<string> Findings { get; set; } = new();
    public int Sources { get; set; }
}
