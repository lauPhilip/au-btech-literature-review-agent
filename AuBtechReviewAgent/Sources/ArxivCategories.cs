using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// arXiv subject categories that limit the arXiv search, such as cs.SE or cs.AI (issue #774).
// A category is an archive (cs, math, hep-th, astro-ph) and, for most archives, a subject class after a dot (SE, CO,
// mes-hall). Only codes of that shape are accepted, so the reviewer's text cannot add anything else to the query sent to
// arXiv. One review may name at most Max categories; invalid codes are left out here and reported by the input guard.
// The canonical form is the one arXiv writes: archive in lower case, a two-letter subject class in capitals (cs.SE) and a
// longer one in lower case (cond-mat.mes-hall). Natural writes the list in plain English for the protocol and the report.
public static class ArxivCategories
{
    public const int Max = 8;

    private static readonly Regex Shape = new(@"^[a-z]+(-[a-z]+)?(\.[a-z]+(-[a-z]+)?)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static List<string> Split(string? text) => (text ?? "")
        .Split(new[] { ',', ';', ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
        .ToList();

    public static bool IsValid(string? code) => !string.IsNullOrWhiteSpace(code) && code.Length <= 30 && Shape.IsMatch(code.Trim());

    public static string Canonical(string code)
    {
        string trimmed = code.Trim();
        int dot = trimmed.IndexOf('.');
        if (dot < 0) return trimmed.ToLowerInvariant();
        string archive = trimmed[..dot].ToLowerInvariant();
        string subject = trimmed[(dot + 1)..];
        return archive + "." + (subject.Length == 2 ? subject.ToUpperInvariant() : subject.ToLowerInvariant());
    }

    public static List<string> Normalize(IEnumerable<string>? codes) => (codes ?? Array.Empty<string>())
        .Where(IsValid)
        .Select(Canonical)
        .Distinct(StringComparer.Ordinal)
        .ToList();

    public static string QueryClause(IReadOnlyList<string> categories) =>
        string.Join("+OR+", categories.Select(c => "cat:" + Uri.EscapeDataString(c)));

    public static string Natural(IReadOnlyList<string> categories, string last = "or") => categories.Count switch
    {
        0 => "",
        1 => categories[0],
        _ => string.Join(", ", categories.Take(categories.Count - 1)) + $" {last} " + categories[^1],
    };
}
