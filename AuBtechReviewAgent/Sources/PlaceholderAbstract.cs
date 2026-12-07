using System;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Text a source or an older run wrote in place of an abstract: the Scopus document type ("Document Classification:
// Article") and "No abstract metadata available". It is record metadata, not text from the paper, so it never counts as
// an abstract, as a quote or as a text to read a design from (issues #1170, #1197, #1198). Clean gives an empty string for
// it, which every step already reads as no abstract. Runs made before the fix still carry the placeholder in their files.
public static class PlaceholderAbstract
{
    private static readonly Regex Placeholder = new(
        @"^\s*\(?\s*(document\s+classification\s*:.*|no\s+abstract(\s+(metadata|text))?(\s+(is\s+)?(available|provided|found))?\b.*|abstract\s+not\s+available\.?)\)?\s*\.?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline, TimeSpan.FromSeconds(1));

    public static bool IsPlaceholder(string? text) => !string.IsNullOrWhiteSpace(text) && Placeholder.IsMatch(text);

    public static string Clean(string? text) => string.IsNullOrWhiteSpace(text) || IsPlaceholder(text) ? "" : text;
}
