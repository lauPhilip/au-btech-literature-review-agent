using System;
using System.Linq;

namespace AuBtechReviewAgent;

// The third reading that settles a disagreement between the two screenings (issue #1138). Settling it by inclusion let
// off-topic studies and earlier reviews into the synthesis: in the benchmark reruns of 7 December 2026 nine of 42
// included studies (Tasarsu) and 15 records (El-Attar) came in only that way. Flipping every disagreement to exclusion
// would lose the review's own studies instead (Kozak: two of four), so a separate model call reads the record against
// the criteria with both screenings' reasoning in front of it and answers Included or Excluded. When a screening names
// an exclusion criterion that applies, the stricter decision stands. The answer is checked in code (AGENTS.md rule 1):
// a decision, a reason, and a criterion quoted word for word from the reviewer's criteria, so a settlement can be
// traced to the words that decided it. The record and the screenings' reasoning are passed as data (PromptSafety.Wrap).
// The prompt has its own version, kept in the cache key with the fingerprint of its fixed text.
public class ThirdReadingAnswer
{
    public string Decision { get; set; } = "";
    public string Reasoning { get; set; } = "";
    public string Criterion { get; set; } = "";
    public string? Confidence { get; set; }
    public string? ExclusionReason { get; set; }

    public bool IsIncluded => Decision.Equals("Included", StringComparison.OrdinalIgnoreCase);

    public ThirdReadingAnswer Normalized() => new()
    {
        Decision = IsIncluded ? "Included" : "Excluded",
        Reasoning = Reasoning.Trim(),
        Criterion = Criterion.Trim(),
        Confidence = string.IsNullOrWhiteSpace(Confidence) ? null : Confidence.Trim().ToLowerInvariant(),
        ExclusionReason = IsIncluded ? null : string.IsNullOrWhiteSpace(ExclusionReason) ? ExclusionReasons.ExclusionMatched : ExclusionReason.Trim().ToLowerInvariant(),
    };
}

public static class ThirdReading
{
    public const string Version = "third-reading-v1";

    public const string Instructions = """
        THIRD READING. Two independent screeners judged the record below against the reviewer's eligibility criteria and disagreed. You are the third reader: decide whether the record meets the criteria.
        Read the record yourself first. Their reasoning is shown only as claims to check against the record; never settle the matter by counting who sounds more sure, and never side with a screener only because it included or only because it excluded.
        1. Check every exclusion threshold against what the record itself is and does. A threshold applies when the record's own work is what it excludes (for example, the record is a review when secondary studies are excluded, or it only tunes or selects within an existing method when that is excluded). A passing mention does not count. If a threshold applies, decide Excluded: when a screener named it, the stricter decision stands.
        2. Check that the record studies the subject of the review. A record about something else, in another field, is Excluded as off-topic, even if it shares a word with the criteria.
        3. Otherwise decide Included only when the title and abstract give positive evidence that the record's main subject meets the inclusion threshold. A record that could fit is not enough, but a record that meets the inclusion threshold and breaks no exclusion threshold is Included.
        4. If the record has no abstract, judge it on the title and venue only, and do not describe an abstract.
        Respond ONLY with a valid minified JSON object matching this structure exactly:
        {"decision":"Included or Excluded","reasoning":"Two or three sentences: what the record is and which threshold decides it.","criterion":"The words of the one threshold above that decided it, copied exactly from the criteria","confidence":"high, medium or low","exclusionReason":"only when Excluded: off-topic, inclusion-not-met or exclusion-matched"}
        """;

    public static string TemplateSha256 => PromptTemplate.Hash(Template(PromptTemplate.Slot("abstract")), Template(""));

    private static string Template(string abstractText) => Prompt(
        new AcademicPaper(PromptTemplate.Slot("id"), PromptTemplate.Slot("title"), abstractText, PromptTemplate.Slot("date"), new() { PromptTemplate.Slot("authors") }, PromptTemplate.Slot("venue")),
        PromptTemplate.Slot("inclusion"), PromptTemplate.Slot("exclusion"), PromptTemplate.Slot("subject"),
        new ScreeningAnswer { Decision = PromptTemplate.Slot("firstDecision"), Reasoning = PromptTemplate.Slot("firstReasoning") },
        new ScreeningAnswer { Decision = PromptTemplate.Slot("secondDecision"), Reasoning = PromptTemplate.Slot("secondReasoning") });

    public static string Prompt(AcademicPaper paper, string inclusionCriteria, string exclusionCriteria, string? reviewSubject, ScreeningAnswer first, ScreeningAnswer second)
    {
        bool noAbstract = string.IsNullOrWhiteSpace(paper.Abstract);
        string record = $"- Title: {paper.Title}\n- Authors: {string.Join(", ", paper.Authors ?? new())}\n- Date Context: {paper.PublishedDate}\n" +
            $"- Publication/Journal Venue: {paper.JournalSource}\n- Abstract: {(noAbstract ? "(none: this record has no abstract)" : paper.Abstract)}";
        string screenings = $"First screening ({first.Decision}): {first.Reasoning}\nSecond screening ({second.Decision}): {second.Reasoning}";
        var parts = new System.Collections.Generic.List<string>
        {
            Instructions,
            "CRITERIA DIRECTIVES (from the reviewer):\n- Inclusion Thresholds: " + inclusionCriteria + "\n- Exclusion Thresholds: " + exclusionCriteria,
        };
        if (!string.IsNullOrWhiteSpace(reviewSubject))
            parts.Add("The review's topic and research questions (use them only to find its subject):\n" + reviewSubject!.Trim());
        parts.Add(PromptSafety.ReviewerInputNotice);
        parts.Add(PromptSafety.DataOnlyNotice);
        parts.Add("THE RECORD:\n" + PromptSafety.Wrap(record, "paper metadata and abstract"));
        parts.Add("THE TWO SCREENINGS:\n" + PromptSafety.Wrap(screenings, "reasoning of the two screenings"));
        return string.Join("\n\n", parts);
    }

    public static string? Validate(ThirdReadingAnswer a, string inclusionCriteria, string exclusionCriteria)
    {
        if (!LlmJson.OneOf(a.Decision, "Included", "Excluded")) return "decision must be exactly \"Included\" or \"Excluded\".";
        if (string.IsNullOrWhiteSpace(a.Reasoning)) return "reasoning must not be empty.";
        if (!string.IsNullOrWhiteSpace(a.Confidence) && !LlmJson.OneOf(a.Confidence, "high", "medium", "low"))
            return "confidence must be \"high\", \"medium\" or \"low\".";
        if (!a.IsIncluded && !string.IsNullOrWhiteSpace(a.ExclusionReason) && !ExclusionReasons.ModelKeys.Contains(a.ExclusionReason.Trim().ToLowerInvariant()))
            return $"exclusionReason must be one of {string.Join(", ", ExclusionReasons.ModelKeys.Select(k => $"\"{k}\""))}.";
        string quote = CitationSupportChecker.Canonical(a.Criterion ?? "");
        if (quote.Length < 6) return "criterion must be the words of the threshold that decided it, copied exactly from the criteria.";
        return CitationSupportChecker.Canonical(inclusionCriteria + " " + exclusionCriteria).Contains(quote, StringComparison.Ordinal)
            ? null
            : "criterion must be copied word for word from the inclusion or exclusion thresholds above; it was not found there.";
    }
}
