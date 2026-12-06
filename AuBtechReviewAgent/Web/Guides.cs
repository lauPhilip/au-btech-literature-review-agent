using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The long-form pages that answer what a researcher searches for (issue #614): the method guides under /guides and
// the page that defines a traceable literature review. Their text is written here, in code, like the glossary, and never
// by a model at run time. A Page has its address, its name in the side list of the trust pages, the small line above
// the title, its heading, the search result and link preview text, the paragraph under the title and its sections in
// order. All lists every page held this way, in the order of the side list and of llms.txt: the definition first, then
// the guides under /guides, then the site's own numbers, then the comparisons under /compare (Compare.Pages). Only the
// guides are found by Find; the others have pages of their own. A paragraph may hold links written as [words](/path);
// only an address on this site or an https address can be one. Parts splits them out, and the page renders every part as
// text, so nothing in a paragraph is ever read as markup. The reading-ease check reads a paragraph without its link
// addresses.
public static partial class Guides
{
    public sealed record Section(string Id, string Heading, IReadOnlyList<string> Paragraphs);

    public sealed record Page(string Path, string Label, string Eyebrow, string Title, string Description, string Lead,
        IReadOnlyList<Section> Sections);

    public const string BasePath = "/guides";

    public static IReadOnlyList<Page> All =>
        new[] { TraceableReview.Page, GuideVerifyCitations.Page, GuideTenQuestions.Page, CitationNumbersText.Page }.Concat(Compare.Pages).ToList();

    public static Page? Find(string? slug) =>
        slug == null ? null : All.FirstOrDefault(g => string.Equals(g.Path, $"{BasePath}/{slug}", StringComparison.OrdinalIgnoreCase));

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

    public static string PlainText(string paragraph) => string.Concat(Parts(paragraph).Select(p => p.Text));

    public static IEnumerable<string> Links(Page page) =>
        page.Sections.SelectMany(s => s.Paragraphs).Prepend(page.Lead).SelectMany(Parts).Where(p => p.Href != null).Select(p => p.Href!);

    [GeneratedRegex(@"\[([^\]]+)\]\(((?:/[^)\s]*)|(?:https://[^)\s]+))\)")]
    private static partial Regex LinkPattern();
}
