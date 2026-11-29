using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

/// <summary>
/// arXiv subject categories that limit the arXiv search (issue #774), such as cs.SE or cs.AI. A category is an archive
/// (cs, math, hep-th, astro-ph) and, for most archives, a subject class after a dot (SE, CO, GA, mes-hall). Only codes of
/// that shape are accepted, so the reviewer's text cannot add anything else to the query sent to arXiv.
/// </summary>
public static class ArxivCategories
{
    /// <summary>The most categories one review may limit arXiv to.</summary>
    public const int Max = 8;

    private static readonly Regex Shape = new(@"^[a-z]+(-[a-z]+)?(\.[a-z]+(-[a-z]+)?)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The codes in a field, split on commas, semicolons and spaces, in the order given.</summary>
    public static List<string> Split(string? text) => (text ?? "")
        .Split(new[] { ',', ';', ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
        .ToList();

    /// <summary>True when <paramref name="code"/> has the shape of an arXiv category.</summary>
    public static bool IsValid(string? code) => !string.IsNullOrWhiteSpace(code) && code.Length <= 30 && Shape.IsMatch(code.Trim());

    /// <summary>
    /// The code as arXiv writes it: the archive in lower case, a two-letter subject class in capitals (cs.SE, math.CO) and
    /// a longer one in lower case (cond-mat.mes-hall, physics.acc-ph).
    /// </summary>
    public static string Canonical(string code)
    {
        string trimmed = code.Trim();
        int dot = trimmed.IndexOf('.');
        if (dot < 0) return trimmed.ToLowerInvariant();
        string archive = trimmed[..dot].ToLowerInvariant();
        string subject = trimmed[(dot + 1)..];
        return archive + "." + (subject.Length == 2 ? subject.ToUpperInvariant() : subject.ToLowerInvariant());
    }

    /// <summary>The valid codes, canonical and without repeats; invalid ones are left out (the input guard reports them).</summary>
    public static List<string> Normalize(IEnumerable<string>? codes) => (codes ?? Array.Empty<string>())
        .Where(IsValid)
        .Select(Canonical)
        .Distinct(StringComparer.Ordinal)
        .ToList();

    /// <summary>The categories for the arXiv query, URL-encoded: "cat:cs.SE+OR+cat:cs.AI".</summary>
    public static string QueryClause(IReadOnlyList<string> categories) =>
        string.Join("+OR+", categories.Select(c => "cat:" + Uri.EscapeDataString(c)));

    /// <summary>The categories in plain English, for the protocol and the report: "cs.SE and cs.AI", "cs.SE, cs.AI or cs.LG".</summary>
    public static string Natural(IReadOnlyList<string> categories, string last = "or") => categories.Count switch
    {
        0 => "",
        1 => categories[0],
        _ => string.Join(", ", categories.Take(categories.Count - 1)) + $" {last} " + categories[^1],
    };
}
