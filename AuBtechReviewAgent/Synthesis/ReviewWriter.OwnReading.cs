using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

/// <summary>
/// A sentence that gives the review's own reading across studies takes no citation, and a theme named in the discussion is
/// one of the review's themes (issue #807, run eff15419). "The remaining gap is that the designs are heterogeneous [17]"
/// and "Together they indicate that fault tolerance is verified mathematically [17]" cited one study for what the review
/// reads across many, so a reader took each as that study's finding. The checks are soft: a sentence is sent back at most
/// twice, then kept with a note on file.
/// </summary>
public static partial class ReviewWriter
{
    /// <summary>The prompt rule that keeps the review's own reading across studies free of a citation (issue #807).</summary>
    public static string OwnReadingRule(WritingProfile profile) =>
        $"A sentence that gives this review's own reading across {profile.Sources}, such as a gap that remains (\"The remaining gap is ...\"), what the {profile.Sources} indicate together (\"Together they indicate ...\") or what a theme as a whole shows, takes no citation: a citation makes a {profile.Source} look like its source. " +
        $"Cite only what one {profile.Source} states itself, and write the review's own reading without a marker.";

    // The review's reading across studies: a gap that remains, what the studies show together, or a claim about a theme.
    private static readonly Regex OwnReading = new(
        @"\b(?:remaining|open|main|key)\s+(?:research\s+)?gaps?\b|\bgaps?\s+(?:is|are|remains?)\b|\btogether,?\s+(?:they|these|the\s+[\p{L}-]+(?:\s+[\p{L}-]+)?)\s+(?:indicate|suggest|show|point|imply|reveal)|\b(?:across|among)\s+(?:the|these|all)\s+(?:[\p{L}-]+\s+)?(?:studies|sources|papers|designs)\b|\b(?:the|this)\s+(?:[\p{L}-]+\s+){0,3}themes?\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// The first sentence that states the review's own reading across studies and carries a single citation, as a message,
    /// or null (issue #807). A sentence with two or more citations is a claim made of several sources and is left to the
    /// support check. Public for unit tests.
    /// </summary>
    public static string? OwnReadingCitedProblem(string? text, string part)
    {
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
            if (CitationSupportChecker.ReferencesIn(sentence).Distinct().Count() == 1 && OwnReading.IsMatch(sentence))
                return $"{part}: \"{sentence.Trim()}\" gives this review's own reading across studies (a gap, a summary or a claim about a theme) but cites one study, so it reads as that study's finding. Write the sentence without a citation, or state only what the one study says.";
        return null;
    }

    private static readonly Regex NamedTheme = new(
        @"\bthe\s+(?<x>[\p{L}-]+(?:\s+(?:and\s+|of\s+)?[\p{L}-]+){0,3}?)\s+themes?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly HashSet<string> NotAName = new(StringComparer.OrdinalIgnoreCase)
    {
        "this", "that", "each", "same", "every", "first", "second", "third", "fourth", "fifth", "last", "next", "previous", "earlier", "other",
        "another", "single", "broad", "broader", "main", "central", "dominant", "a", "an", "one", "two", "three", "four", "five", "six", "and", "of", "whole", "overall",
    };

    /// <summary>
    /// The first sentence that names a theme ("the evaluation theme") that no theme of the review is called, as a message,
    /// or null (issue #807): every word of the name must be in the title of one theme. Public for unit tests.
    /// </summary>
    public static string? UnknownThemeNamedProblem(string? text, IEnumerable<string> themeNames, string part)
    {
        var names = themeNames.Select(n => (n ?? "").ToLowerInvariant()).Where(n => n.Length > 0).ToList();
        if (names.Count == 0) return null;
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
            foreach (Match m in NamedTheme.Matches(sentence))
            {
                var words = m.Groups["x"].Value.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !NotAName.Contains(w)).ToList();
                if (words.Count > 0 && words.All(w => !NotAName.Contains(w)) && !names.Any(n => words.All(n.Contains)))
                    return $"{part}: \"{sentence.Trim()}\" names \"the {m.Groups["x"].Value} theme\", which is not one of the review's themes ({string.Join("; ", themeNames.Select(ThemeNameInText))}). Name the theme as the results do, or leave the name out.";
            }
        return null;
    }
}
