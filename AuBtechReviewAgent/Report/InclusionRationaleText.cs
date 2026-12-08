using System;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Table A.1's "Inclusion Rationale" in plain words (#1154). The screening log's reasoning holds what code did to the
// answer ("(Kept in code: ...)", "(Reason set to off-topic in code: ...)") and, for a record the two screenings disagreed
// on, the opening "The two independent screenings disagreed (first: ..., second: ...)" with the reasoning of the third
// reading or of the first screening. The ledger keeps all of it; the table gives the reason the study was included and
// says in one short phrase how a disagreement was settled. A first screening that excluded the record argued for
// exclusion, so its reasoning is not shown as the reason for inclusion. No model is asked.
public static class InclusionRationaleText
{
    private static readonly Regex Disagreed = new(@"^\s*The two independent screenings disagreed \(first: (?<first>\w+), second: (?<second>\w+)\)(?<rest>.*)$",
        RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly Regex CodeNote = new(@"^\s*\((Kept in code|Excluded in code|Reason set to [\w-]+ in code)\b",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public const string ThirdReading = "The two screenings disagreed, and a third reading included it.";

    public const string KeptOnDisagreement = "The two screenings disagreed, so it was kept and flagged for a person to check.";

    public const string KeptWithoutAbstract = "It has no abstract, so it was kept for a person to check.";

    public static string For(string? reasoning)
    {
        string text = (reasoning ?? "").Trim();
        var match = Disagreed.Match(text);
        if (!match.Success) return Join(WithoutCodeNotes(text, out bool kept), kept ? KeptWithoutAbstract : null);
        string rest = match.Groups["rest"].Value;
        int third = rest.IndexOf("Third reading: ", StringComparison.Ordinal);
        if (third >= 0) return Join(WithoutCodeNotes(rest[(third + "Third reading: ".Length)..], out _), ThirdReading);
        int first = rest.IndexOf("First screening: ", StringComparison.Ordinal);
        bool firstIncluded = match.Groups["first"].Value.Equals("Included", StringComparison.OrdinalIgnoreCase);
        string reason = first >= 0 && firstIncluded ? WithoutCodeNotes(rest[(first + "First screening: ".Length)..], out _) : "";
        return Join(reason, KeptOnDisagreement);
    }

    private static string WithoutCodeNotes(string text, out bool keptInCode)
    {
        keptInCode = false;
        text = text.Trim();
        while (CodeNote.IsMatch(text))
        {
            keptInCode |= text.TrimStart().StartsWith("(Kept in code", StringComparison.Ordinal);
            int end = ClosingParenthesis(text);
            if (end < 0) break;
            text = text[(end + 1)..].Trim();
        }
        return text;
    }

    private static int ClosingParenthesis(string text)
    {
        int depth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '(') depth++;
            else if (text[i] == ')' && --depth == 0) return i;
        }
        return -1;
    }

    private static string Join(string reason, string? phrase) =>
        phrase == null ? reason : reason.Length == 0 ? phrase : $"{reason.TrimEnd()} ({phrase.TrimEnd('.')}.)";
}
