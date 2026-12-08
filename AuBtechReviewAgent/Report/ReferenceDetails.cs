using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The parts of a reference beyond author, year, title and venue: volume, issue, pages (a range with an en dash,
// "10–20", or a single page) or the article number of a journal that numbers articles instead of pages, the publisher
// (printed for proceedings papers as APA 7 asks), the book and editors of a chapter when a service names the book apart
// from its series (#678), and the arXiv identifier without its version. They come from the source's venue string ("IEEE
// Access, vol. 12, no. 3, pp. 10-20") or from the reference enrichment by DOI (Crossref, OpenAlex) or arXiv ID.
// EnrichedFrom maps every field the enrichment filled to the service it came from, so each part of a reference can be
// traced to a saved answer. Merging takes only the fields this copy lacks. The arXiv identifier is read from a DOI, an
// address or a record id in the new style ("10.48550/arXiv.2607.02703", "http://arxiv.org/abs/2607.02703v1",
// "arXiv:2607.02703"). Tidied for print (#1160, #1175), a volume, issue or page loses its leading zeros ("07" gives
// "7", "01–13" gives "1–13"), an issue range takes the en dash like a page range, and a lone page gives way to the
// article number when the record has one, since such a journal numbers its articles instead of its pages. A range that
// starts and ends on the same page ("515-515", Crossref for a meeting abstract, #1186) is that one page. Issns are the
// journal's ISSNs from Crossref or OpenAlex, written "2076-3417", so the SJR quartile is found by ISSN rather than by a
// name that two journals share (#1142); they are not printed and are not a filled field of the reference.
public sealed class ReferenceDetails
{
    public string? Volume { get; set; }
    public string? Issue { get; set; }

    public string? Pages { get; set; }

    public string? ArticleNumber { get; set; }

    public string? Publisher { get; set; }

    public string? Book { get; set; }

    public List<string>? Editors { get; set; }

    public string? ArxivId { get; set; }

    public Dictionary<string, string>? EnrichedFrom { get; set; }

    public List<string>? Issns { get; set; }

    public bool IsEmpty => Volume == null && Issue == null && Pages == null && ArticleNumber == null && Publisher == null && ArxivId == null
        && Book == null && (Editors == null || Editors.Count == 0) && (Issns == null || Issns.Count == 0);

    public ReferenceDetails Or(ReferenceDetails? other) => other == null ? this : new ReferenceDetails
    {
        Volume = Volume ?? other.Volume,
        Issue = Issue ?? other.Issue,
        Pages = Pages ?? other.Pages,
        ArticleNumber = ArticleNumber ?? other.ArticleNumber,
        Publisher = Publisher ?? other.Publisher,
        ArxivId = ArxivId ?? other.ArxivId,
        Book = Book ?? other.Book,
        Editors = Editors ?? other.Editors,
        EnrichedFrom = EnrichedFrom ?? other.EnrichedFrom,
        Issns = Issns ?? other.Issns,
    };

    public ReferenceDetails Tidied() => new()
    {
        Volume = NoLeadingZeros(Volume),
        Issue = NoLeadingZeros(PageRange(Issue)),
        Pages = ArticleNumber != null && Pages != null && !PageRange(Pages)!.Contains('–') ? null : NoLeadingZeros(PageRange(Pages)),
        ArticleNumber = ArticleNumber,
        Publisher = Publisher,
        ArxivId = ArxivId,
        Book = Book,
        Editors = Editors,
        EnrichedFrom = EnrichedFrom,
        Issns = Issns,
    };

    public static string? Issn(string? value)
    {
        string digits = Regex.Replace((value ?? "").ToUpperInvariant(), @"[^0-9X]", "");
        return Regex.IsMatch(digits, @"^\d{7}[0-9X]$") ? $"{digits[..4]}-{digits[4..]}" : null;
    }

    public static List<string>? IssnList(IEnumerable<string?> values)
    {
        var list = values.Select(Issn).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        return list.Count == 0 ? null : list;
    }

    private static string? NoLeadingZeros(string? value) =>
        value == null ? null : Regex.Replace(value, @"(?<![\p{L}\p{N}])0+(?=\d)", "");

    public static string? PageRange(string? pages)
    {
        string p = Regex.Replace((pages ?? "").Trim(), @"\s*[-‐-—]+\s*", "–");
        if (Regex.Match(p, @"^(?<page>[^–]+)–(?<end>[^–]+)$") is { Success: true } m && m.Groups["page"].Value == m.Groups["end"].Value) p = m.Groups["page"].Value;
        return p.Length == 0 ? null : p;
    }

    public static (string Start, string? End) SplitPages(string pages)
    {
        var parts = pages.Split('–', 2, StringSplitOptions.TrimEntries);
        return (parts[0], parts.Length > 1 && parts[1].Length > 0 ? parts[1] : null);
    }

    private static readonly Regex ArxivPattern = new(@"(?:10\.48550/arxiv\.|arxiv\.org/(?:abs|pdf)/|arxiv:)(\d{4}\.\d{4,5}|[a-z-]+(?:\.[a-z]{2})?/\d{7})(?:v\d+)?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? ArxivIdOf(params string?[] candidates)
    {
        foreach (var c in candidates)
        {
            var m = ArxivPattern.Match(c ?? "");
            if (m.Success) return m.Groups[1].Value;
        }
        return null;
    }
}
