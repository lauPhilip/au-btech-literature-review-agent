using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The screening model's structured answer for one record, and its checks (AGENTS.md rule 1). The decision is Included
// or Excluded with a reasoning; confidence is high, medium or low, and the exclusion reason one of
// ExclusionReasons.ModelKeys; both are optional so older answers stay valid. The criterion parts (#564) and the record's
// subject (#962) come from the systematic screening only. A record without an abstract may not have its reasoning or
// summary describe one (#132: "The abstract suggests a simulation-based evaluation" for a record with none); saying that
// there is none ("no abstract", "the abstract is missing") is fine.
public class ScreeningAnswer
{
    public string Decision { get; set; } = "";
    public string Reasoning { get; set; } = "";
    public string BriefSummary { get; set; } = "";
    public string? Confidence { get; set; }
    public string? ExclusionReason { get; set; }
    public List<CriterionCheck>? CriteriaParts { get; set; }
    public string? RecordSubject { get; set; }
    public string? OnSubject { get; set; }

    public bool IsIncluded => Decision.Equals("Included", StringComparison.OrdinalIgnoreCase);

    public static string? Validate(ScreeningAnswer a)
    {
        if (!LlmJson.OneOf(a.Decision, "Included", "Excluded")) return "decision must be exactly \"Included\" or \"Excluded\".";
        if (string.IsNullOrWhiteSpace(a.Reasoning)) return "reasoning must not be empty.";
        if (!string.IsNullOrWhiteSpace(a.Confidence) && !LlmJson.OneOf(a.Confidence, "high", "medium", "low"))
            return "confidence must be \"high\", \"medium\" or \"low\".";
        if (!a.IsIncluded && !string.IsNullOrWhiteSpace(a.ExclusionReason) && !ExclusionReasons.ModelKeys.Contains(a.ExclusionReason.Trim().ToLowerInvariant()))
            return $"exclusionReason must be one of {string.Join(", ", ExclusionReasons.ModelKeys.Select(k => $"\"{k}\""))}.";
        return null;
    }

    public static string? ValidateWithoutAbstract(ScreeningAnswer a) =>
        Validate(a) ?? (ClaimsAnAbstract(a.Reasoning) || ClaimsAnAbstract(a.BriefSummary)
            ? "This record has no abstract, but your reasoning or summary refers to one. Base both on the title and venue only, and do not describe an abstract."
            : null);

    private static readonly Regex NoAbstractPhrase = new(
        @"\b(?:no|without|missing|lacks?|lacking|absent|unavailable|empty)\W+(?:\w+\W+){0,2}?abstracts?\b" +
        @"|\babstracts?\W+(?:\w+\W+){0,2}?(?:missing|absent|unavailable|empty|not\s+(?:available|provided|given|present))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex AbstractWord = new(@"\babstracts?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool ClaimsAnAbstract(string? text) =>
        !string.IsNullOrWhiteSpace(text) && AbstractWord.IsMatch(NoAbstractPhrase.Replace(text, " "));

    public ScreeningAnswer Normalized() => new()
    {
        Decision = IsIncluded ? "Included" : "Excluded",
        Reasoning = Reasoning.Trim(),
        BriefSummary = string.IsNullOrWhiteSpace(BriefSummary) ? "N/A" : BriefSummary.Trim(),
        Confidence = string.IsNullOrWhiteSpace(Confidence) ? null : Confidence.Trim().ToLowerInvariant(),
        ExclusionReason = IsIncluded || string.IsNullOrWhiteSpace(ExclusionReason) ? null : ExclusionReason.Trim().ToLowerInvariant(),
        CriteriaParts = CriteriaParts is { Count: > 0 } ? CriteriaParts : null,
        RecordSubject = string.IsNullOrWhiteSpace(RecordSubject) ? null : RecordSubject.Trim(),
        OnSubject = string.IsNullOrWhiteSpace(OnSubject) ? null : OnSubject.Trim().ToLowerInvariant(),
    };
}
