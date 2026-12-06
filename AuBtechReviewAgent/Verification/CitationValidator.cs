using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Traceability guardrail for generated report text. Language models occasionally write inline citation markers such as
// [56] or [42, 75] that point at no entry in the run's reference list. ValidateAndStrip removes every number outside
// 1..referenceCount from a single "[n]" or grouped "[n, m]" marker, keeps the valid ones, removes a marker whose numbers
// are all invalid, and records each removal (StrippedCitation, with the field it came from) for the audit trail, so a
// report never ships a citation that cannot be traced back to a real source. An empty text, or a reference count of zero
// or less, is returned unchanged with nothing reported. A range ("[2-4]" or "[2–4]") is read as the citation check reads
// it (CitationSupportChecker.ReferencesIn), so it is kept only when both its ends are in the list and it rises; the
// property tests of #1016 found "[2-60]" kept in a list of ten. Pure and free of side effects, so it can be tested on its own.
public record StrippedCitation(string Field, string InvalidMarker, int ReferenceListSize, string Action);

public record CitationValidationResult(string CleanedText, IReadOnlyList<StrippedCitation> Stripped);

public static class CitationValidator
{
    internal const string OutOfRangeAction = "Stripped - out of range of the run's reference list";

    private static readonly Regex CitationMarker = new(@"\[(\d+(?:\s*[,–-]\s*\d+)*)\]", RegexOptions.Compiled);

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
                if (Valid(numStr, referenceCount))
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

    private static bool Valid(string part, int referenceCount)
    {
        var ends = part.Split(new[] { '-', '–' }, StringSplitOptions.TrimEntries);
        var numbers = ends.Select(e => int.TryParse(e, out int n) && n >= 1 && n <= referenceCount ? n : 0).ToList();
        return numbers.All(n => n > 0) && (numbers.Count == 1 || numbers.Count == 2 && numbers[0] < numbers[1]);
    }
}
