using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// Puts what the reference enrichment found into a study's screening record: it fills gaps and never overrides what the
// source gave, except an author list that a better one replaces. A list a source gave in part ("et al.") or not at all
// is replaced; otherwise only by one with at least as many names whose parts are known, or by a longer one. Given and
// family fields (Crossref) come first, as they need no guess about which name is the surname. A book series is not
// where a chapter was published; the book is (#678). The published version of an arXiv preprint is cited as APA 7 cites
// the version of record (#566): its DOI, year, venue and details replace the preprint's and the arXiv number is kept.
// The reference is then built again in code (ApaCitationBuilder), and every filled or replaced field is named in
// ReferenceDetails.EnrichedFrom. A registry for the work's own identifier corrects what the source got wrong (#1140): a
// list with a repeated name, or a list whose family names differ from Crossref's or arXiv's, is replaced by theirs, and
// a venue that differs from Crossref's (neither holds the other) is replaced by Crossref's. A title the source broke
// with a space inside a word ("d iagnostics" from IEEE, #1159) is replaced by the registry's: the same letters in fewer
// words, so no other change to the title can come in this way. The reference before and after stays in
// reference-enrichment.json. The journal's ISSNs are kept from the first answer that has them, Crossref first, for the
// SJR quartile (#1142); they are not a filled field, since the reference does not print them.
public static class ReferenceMerge
{
    public static ScreeningLog Merge(ScreeningLog log, IReadOnlyList<ReferenceAnswer> answers, IDictionary<string, string> filled)
    {
        if (answers.Count == 0) return log;
        var authors = log.Authors ?? new List<string>();
        var details = log.Details == null ? new ReferenceDetails() : Copy(log.Details);
        string venue = log.VenueName ?? "";

        var candidate = answers.Where(a => a.Authors.Count > 0).OrderByDescending(a => a.StructuredNames).FirstOrDefault();
        if (candidate != null && BetterAuthors(authors, candidate)
            && ApaCitationBuilder.FormatAuthorList(candidate.Authors) != ApaCitationBuilder.FormatAuthorList(authors))
        {
            authors = candidate.Authors.ToList();
            filled["authors"] = candidate.Service;
        }
        if (venue.Length > 0 && answers.FirstOrDefault(a => a.Service == ReferenceAnswers.Crossref && a.Venue.Length > 0) is { } registry
            && !Holds(registry.Venue, venue) && !Holds(venue, registry.Venue))
        {
            venue = registry.Venue;
            filled["venue"] = registry.Service;
        }
        else if (venue.Length == 0 && answers.FirstOrDefault(a => a.Venue.Length > 0) is { } withVenue)
        {
            venue = withVenue.Venue;
            filled["venue"] = withVenue.Service;
        }
        else if (ApaCitationBuilder.IsBookSeries(venue) && answers.FirstOrDefault(a => a.Details.Book != null) is { } withBook)
        {
            venue = withBook.Details.Book!;
            filled["venue"] = withBook.Service;
        }
        string title = log.Title;
        if (answers.OrderBy(a => a.Service == ReferenceAnswers.Crossref ? 0 : 1).FirstOrDefault(a => MendsBrokenWord(log.Title, a.Title)) is { } mended)
        {
            title = mended.Title.Trim();
            filled["title"] = mended.Service;
        }
        foreach (var a in answers)
        {
            details.Volume ??= Take("volume", a.Details.Volume, a.Service, filled);
            details.Issue ??= Take("issue", a.Details.Issue, a.Service, filled);
            details.Pages ??= Take("pages", a.Details.Pages, a.Service, filled);
            details.ArticleNumber ??= Take("articleNumber", a.Details.ArticleNumber, a.Service, filled);
            details.Publisher ??= Take("publisher", a.Details.Publisher, a.Service, filled);
            details.Book ??= Take("book", a.Details.Book, a.Service, filled);
            if (details.Editors == null && a.Details.Editors is { Count: > 0 } editors)
            {
                details.Editors = editors.ToList();
                filled["editors"] = a.Service;
            }
        }
        var issns = details.Issns ?? answers.OrderBy(a => a.Service == ReferenceAnswers.Crossref ? 0 : 1).Select(a => a.Details.Issns).FirstOrDefault(i => i is { Count: > 0 });
        if (filled.Count == 0)
        {
            if (issns == null || details.Issns != null) return log;
            details.Issns = issns;
            return log with { Details = details };
        }

        details.Issns = issns;
        details.EnrichedFrom = new Dictionary<string, string>(filled);
        var paper = new AcademicPaper(log.PaperId, title, "", log.Year > 0 ? $"Published: {log.Year}" : "Published: ", authors, venue, log.Doi, log.Url);
        var apa = ApaCitationBuilder.Build(paper, details);
        return log with
        {
            Title = title,
            Authors = authors,
            VenueName = apa.VenueName,
            VenueType = apa.VenueType,
            ApaCitation = apa.Citation,
            Details = apa.Details ?? details,
        };
    }

    public static ScreeningLog Published(ScreeningLog log, ReferenceAnswer published, string doi, int year, IDictionary<string, string> filled)
    {
        var authors = log.Authors ?? new List<string>();
        if (published.Authors.Count > 0 && BetterAuthors(authors, published)) { authors = published.Authors.ToList(); filled["authors"] = published.Service; }
        foreach (var field in new[] { "doi", "venue" }) filled[field] = published.Service;
        if (year > 0) filled["year"] = published.Service;
        var details = new ReferenceDetails
        {
            Volume = published.Details.Volume, Issue = published.Details.Issue, Pages = published.Details.Pages,
            ArticleNumber = published.Details.ArticleNumber, Publisher = published.Details.Publisher,
            ArxivId = log.Details?.ArxivId ?? ReferenceDetails.ArxivIdOf(log.Doi, log.PaperId, log.Url),
            Issns = published.Details.Issns,
        };
        foreach (var (field, value) in new[] { ("volume", details.Volume), ("issue", details.Issue), ("pages", details.Pages), ("articleNumber", details.ArticleNumber), ("publisher", details.Publisher) })
            if (value != null) filled[field] = published.Service;
        details.EnrichedFrom = new Dictionary<string, string>(filled);
        int citedYear = year > 0 ? year : log.Year;
        var paper = new AcademicPaper(log.PaperId, log.Title, "", citedYear > 0 ? $"Published: {citedYear}" : "Published: ", authors, published.Venue, doi, $"https://doi.org/{doi}");
        var apa = ApaCitationBuilder.Build(paper, details);
        return log with
        {
            Authors = authors,
            Doi = doi,
            Year = apa.Year,
            VenueName = apa.VenueName,
            VenueType = apa.VenueType,
            ApaCitation = apa.Citation,
            Details = apa.Details ?? details,
        };
    }

    private static bool BetterAuthors(IReadOnlyList<string> current, ReferenceAnswer candidate)
    {
        bool partial = current.Any(a => a.Trim().Equals(ApaCitationBuilder.EtAl, StringComparison.OrdinalIgnoreCase));
        int named = current.Count(a => !a.Trim().Equals(ApaCitationBuilder.EtAl, StringComparison.OrdinalIgnoreCase));
        return named == 0 || partial || candidate.Authors.Count > named || (candidate.StructuredNames && candidate.Authors.Count == named)
            || HasRepeatedName(current) || (candidate.Service is ReferenceAnswers.Crossref or ReferenceAnswers.Arxiv
                && !Families(current).SetEquals(Families(candidate.Authors)));
    }

    public static bool HasRepeatedName(IEnumerable<string>? authors) =>
        (authors ?? Enumerable.Empty<string>()).Select(ApaCitationBuilder.FormatAuthor).Where(a => a.Length > 0 && a != ApaCitationBuilder.EtAl)
            .GroupBy(a => a, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1);

    private static HashSet<string> Families(IEnumerable<string> authors) =>
        authors.Select(ApaCitationBuilder.FormatAuthor).Where(a => a.Length > 0 && a != ApaCitationBuilder.EtAl)
            .Select(a => a.Split(',')[0].Trim().ToLowerInvariant()).ToHashSet();

    public static bool MendsBrokenWord(string? source, string? registry)
    {
        string s = Letters(source ?? ""), r = Letters(registry ?? "");
        return s.Length > 0 && s == r && Words(source) > Words(registry);
    }

    private static int Words(string? title) => (title ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    private static bool Holds(string outer, string inner)
    {
        string o = Letters(outer), i = Letters(inner);
        return i.Length > 0 && o.Contains(i, StringComparison.Ordinal);
    }

    private static string Letters(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    private static string? Take(string field, string? value, string service, IDictionary<string, string> filled)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        filled[field] = service;
        return value.Trim();
    }

    private static ReferenceDetails Copy(ReferenceDetails d) => new()
    {
        Volume = d.Volume, Issue = d.Issue, Pages = d.Pages, ArticleNumber = d.ArticleNumber, Publisher = d.Publisher, ArxivId = d.ArxivId,
        Book = d.Book, Editors = d.Editors?.ToList(), Issns = d.Issns?.ToList(),
    };
}
