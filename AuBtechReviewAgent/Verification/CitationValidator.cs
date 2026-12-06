using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Traceability guardrail for generated report text. Language models occasionally write inline citation markers such as
// [56] or [42, 75] that point at no entry in the run's reference list. ValidateAndStrip removes every number outside
// 1..referenceCount from a single "[n]" or grouped "[n, m]" marker, keeps the valid ones, removes a marker whose numbers
// are all invalid, and records each removal (StrippedCitation, with the field it came from) for the audit trail, so a
// report never ships a citation that cannot be traced back to a real source. An empty text, or a reference count of zero
// or less, is returned unchanged with nothing reported. Pure and free of side effects, so it can be tested on its own.
public record StrippedCitation(string Field, string InvalidMarker, int ReferenceListSize, string Action);

public record CitationValidationResult(string CleanedText, IReadOnlyList<StrippedCitation> Stripped);

public static class CitationValidator
{
    internal const string OutOfRangeAction = "Stripped - out of range of the run's reference list";

    private static readonly Regex CitationMarker = new(@"\[(\d+(?:\s*,\s*\d+)*)\]", RegexOptions.Compiled);

    public static CitationValidationResult ValidateAndStrip(string? text, int referenceCount, string fieldName)
    {
        var stripped = new List<StrippedCitation>();

        if (string.IsNullOrWhiteSpace(text) || referenceCount <= 0)
        {
            return new CitationValidationResult(text ?? string.Empty, stripped);
        }

        string cleaned = CitationMarker.Replace(text, match =>
        {
            var numbers = match.Groups[1].Value.Split(',').Select(n => n.Trim());
            var validNumbers = new List<string>();

            foreach (var numStr in numbers)
            {
                if (int.TryParse(numStr, out int num) && num >= 1 && num <= referenceCount)
                {
                    validNumbers.Add(numStr);
                }
                else
                {
                    stripped.Add(new StrippedCitation(fieldName, numStr, referenceCount, OutOfRangeAction));
                }
            }

            return validNumbers.Count > 0 ? $"[{string.Join(", ", validNumbers)}]" : "";
        });

        return new CitationValidationResult(cleaned, stripped);
    }
}
