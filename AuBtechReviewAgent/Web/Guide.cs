using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

/// <summary>
/// The long-form pages that answer what a researcher searches for (issue #614): the method guides under /guides and
/// the page that defines a traceable literature review. Their text is written here, in code, like the glossary, and
/// never by a model at run time. A paragraph may hold links written as [words](/path); <see cref="Parts"/> splits
/// them out, and the page renders every part as text, so nothing in a paragraph is ever read as markup.
/// </summary>
public static partial class Guides
{
    public sealed record Section(string Id, string Heading, IReadOnlyList<string> Paragraphs);

    /// <summary>One page: its address, its titles, the paragraph under the title and its sections in order.</summary>
    /// <param name="Path">The page's address.</param>
    /// <param name="Label">Its name in the side list of the trust pages.</param>
    /// <param name="Eyebrow">The small line above the title.</param>
    /// <param name="Title">The page's heading.</param>
    /// <param name="Description">The search result and link preview text.</param>
    /// <param name="Lead">The paragraph under the title.</param>
    /// <param name="Sections">The sections, in order.</param>
    public sealed record Page(string Path, string Label, string Eyebrow, string Title, string Description, string Lead,
        IReadOnlyList<Section> Sections);

    public const string BasePath = "/guides";

    /// <summary>
    /// Every page held this way, in the order of the side list and of llms.txt: the definition first, then the guides
    /// under /guides, then the site's own numbers, then the comparisons under /compare (<see cref="Compare.Pages"/>).
    /// Only the guides are found by <see cref="Find"/>; the others have pages of their own.
    /// </summary>
    public static IReadOnlyList<Page> All =>
        new[] { TraceableReview.Page, GuideVerifyCitations.Page, GuideTenQuestions.Page, CitationNumbersText.Page }.Concat(Compare.Pages).ToList();

    /// <summary>The guide at /guides/{slug}, or null for any other slug; a page outside /guides is never found here.</summary>
    public static Page? Find(string? slug) =>
        slug == null ? null : All.FirstOrDefault(g => string.Equals(g.Path, $"{BasePath}/{slug}", StringComparison.OrdinalIgnoreCase));

    /// <summary>A paragraph as plain text and links, in order; a part with an address is a link.</summary>
    public static IReadOnlyList<(string Text, string? Href)> Parts(string paragraph)
    {
        var parts = new List<(string, string?)>();
        int at = 0;
        foreach (Match m in LinkPattern().Matches(paragraph))
        {
            if (m.Index > at) parts.Add((paragraph[at..m.Index], null));
            parts.Add((m.Groups[1].Value, m.Groups[2].Value));
            at = m.Index + m.Length;
        }
        if (at < paragraph.Length) parts.Add((paragraph[at..], null));
        return parts;
    }

    /// <summary>The paragraph as a reader sees it, without the link addresses (for the reading-ease check).</summary>
    public static string PlainText(string paragraph) => string.Concat(Parts(paragraph).Select(p => p.Text));

    /// <summary>Every link address on a page, in order.</summary>
    public static IEnumerable<string> Links(Page page) =>
        page.Sections.SelectMany(s => s.Paragraphs).Prepend(page.Lead).SelectMany(Parts).Where(p => p.Href != null).Select(p => p.Href!);

    // Only an address on this site or an https address can be written into a link.
    [GeneratedRegex(@"\[([^\]]+)\]\(((?:/[^)\s]*)|(?:https://[^)\s]+))\)")]
    private static partial Regex LinkPattern();
}
