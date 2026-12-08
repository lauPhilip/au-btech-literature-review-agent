using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Builds APA 7th-edition reference strings directly from the metadata a source API returned, instead of asking the
// language model to write them. The model used to invent authors, years, page ranges and DOI placeholders
// ("https://doi.org/XXX"); building the string in code means every part of a reference traces back to a field in the
// source record, and missing data stays visibly missing ("n.d.", no DOI) rather than being filled in. Only a DOI that
// looks real is printed, and only an http(s) link, so a javascript: address from a source never reaches the list.
//
// Rules kept: details from the reference enrichment (Crossref, OpenAlex, arXiv) win over what the venue string carries,
// such as "IEEE Access, vol. 12, no. 3, pp. 10-20". Placeholder venues some adapters fill in are never printed or used
// for the quartile lookup. A venue that repeats the title means the work stands alone, with its title in italics.
// arXiv's journal reference is cited with that version's year, not the preprint's (#566), and a chapter whose book the
// enrichment named is cited in that book, not its series (#678). An arXiv record without a journal reference is a
// preprint cited with its identifier (APA 7, 10.8), a proceedings paper is a chapter (10.5), and so is a meeting
// abstract ("ECS Meeting Abstracts", which Crossref types as a journal article, #1186), volume and issue sit
// outside the italic journal name (#151), a reference with no author starts with its title, and a venue with only the
// arXiv link says it is the preprint. The title is in sentence case without a closing full stop (#567): words with more
// than one capital or with digits keep their case, a known proper noun keeps its capital, and a title in capitals keeps
// short non-words such as "AI"; the original title stays in the ledger and in reference-enrichment.json. A trailing
// year in a venue is dropped, and so are a link and braces that an arXiv journal reference can carry (#1140), and
// asterisks are removed from every field, so the asterisks around italic runs always
// pair up for ItalicSpans, which lets a page set them in italics (#128); an older reference with an unpaired asterisk
// is shown plain.
//
// ReferenceOrder is the one ordering of the run's reference list: the [n] numbers the model cites, the extraction table
// and the LaTeX bibliography must all use it, or the numbers drift. It alphabetises as APA 7 does (9.44): letter by
// letter, ignoring case, accents and italic markers, so "Öner" sorts with O and "Østergaard" before "Pajo", with
// nothing before something ("Lee, J." before "Leeds, A.").
public static partial class ApaCitationBuilder
{
    public static readonly StringComparer ReferenceOrder = new ApaOrder();

    private sealed class ApaOrder : StringComparer
    {
        private static readonly CompareInfo Letters = CultureInfo.InvariantCulture.CompareInfo;
        private const CompareOptions Options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreKanaType | CompareOptions.IgnoreWidth;

        private static string Plain(string? text) => (text ?? "").Replace("*", "", StringComparison.Ordinal);

        public override int Compare(string? x, string? y) => Letters.Compare(Plain(x), Plain(y), Options);
        public override bool Equals(string? x, string? y) => Compare(x, y) == 0;
        public override int GetHashCode(string obj) => Letters.GetHashCode(Plain(obj), Options);
    }

    public record ApaResult(string Citation, string VenueType, string VenueName, int Year)
    {
        public ReferenceDetails? Details { get; init; }
    }

    private static readonly string[] PlaceholderVenues =
    {
        "Google Scholar Indexed Publication",
        "ResearchGate Institutional Preprint",
        "IEEE Publication",
        "Scopus Indexed Journal",
    };

    private static readonly Regex VolumeIssuePattern = new(
        @"^(?<name>.+?),?\s+vol(?:ume|\.)?\s*(?<vol>\d+)(?:,?\s*(?:issue|no\.?|number)\s*(?<iss>\d+))?(?:,?\s*(?:pp?\.?|pages?)\s*(?<pages>\d+(?:\s*[-\u2013]+\s*\d+)?))?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ConferencePattern =
        new(@"\b(conference|proceedings|symposium|workshop|congress|meeting)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public const string BookChapters = "Book chapters";

    private static readonly Regex BookPattern = new(@"\bbook series\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static ApaResult Build(AcademicPaper paper, ReferenceDetails? known = null)
    {
        string authors = FormatAuthorList(paper.Authors ?? new List<string>());
        int year = ExtractYear(paper.PublishedDate);
        string title = TitleAsGiven(paper.Title);
        string venue = CleanVenue(paper.JournalSource);
        string? venuePages = null;
        if (HoldsCitation(venue, title)) (venue, venuePages) = VenueFromCitation(venue, title);
        if (Comparable(venue) == Comparable(title)) venue = "";
        var parsed = new ReferenceDetails { ArxivId = ReferenceDetails.ArxivIdOf(paper.Doi, paper.Id, paper.Url, paper.JournalSource), Pages = venuePages };
        var volumeIssue = VolumeIssuePattern.Match(venue);
        if (volumeIssue.Success && (!ConferencePattern.IsMatch(venue) || IsJournalNamedProceedings(venue)))
        {
            venue = volumeIssue.Groups["name"].Value.Trim().TrimEnd(',');
            parsed.Volume = volumeIssue.Groups["vol"].Value;
            if (volumeIssue.Groups["iss"].Success) parsed.Issue = volumeIssue.Groups["iss"].Value;
            if (volumeIssue.Groups["pages"].Success) parsed.Pages = ReferenceDetails.PageRange(volumeIssue.Groups["pages"].Value);
        }
        else if (JournalRef.Parse(venue) is { } journalRef)
        {
            venue = journalRef.Name;
            (parsed.Volume, parsed.Issue, parsed.Pages, parsed.ArticleNumber) = (journalRef.Volume, journalRef.Issue, journalRef.Pages, journalRef.ArticleNumber);
            if (parsed.ArxivId != null) year = journalRef.Year;
        }
        string yearText = year > 0 ? year.ToString() : "n.d.";
        var details = (known ?? new ReferenceDetails()).Or(parsed).Tidied();
        string link = BuildLink(paper);

        if (details.Book != null) venue = CleanText(details.Book).TrimEnd('.');

        string venueType;
        string venuePart;
        bool standAlone = string.IsNullOrEmpty(venue);
        if (details.Book != null)
        {
            venueType = BookChapters;
            venuePart = ChapterPart(venue, details);
        }
        else if (standAlone)
        {
            venueType = "Preprints";
            venuePart = details.ArxivId != null ? "arXiv." : "";
        }
        else if (ConferencePattern.IsMatch(venue) && !venue.Contains("Transactions", StringComparison.OrdinalIgnoreCase)
                 && !IsJournalNamedProceedings(venue))
        {
            venueType = "Conferences";
            var inParens = new List<string>();
            if (details.Volume != null) inParens.Add($"Vol. {details.Volume}");
            if (details.Pages != null) inParens.Add((details.Pages.Contains('\u2013') ? "pp. " : "p. ") + details.Pages);
            else if (details.ArticleNumber != null) inParens.Add($"Article {details.ArticleNumber}");
            venuePart = $"In *{venue}*" + (inParens.Count > 0 ? $" ({string.Join(", ", inParens)})" : "") + ".";
            if (!string.IsNullOrWhiteSpace(details.Publisher) && Comparable(details.Publisher) != Comparable(venue))
                venuePart += $" {CleanText(details.Publisher).TrimEnd('.')}.";
        }
        else
        {
            venueType = venue.Contains("Transactions", StringComparison.OrdinalIgnoreCase) ? "Transactions"
                : BookPattern.IsMatch(venue) ? BookChapters : "Journals";
            venuePart = $"*{venue}*{JournalLocator(details)}.";
        }

        string titlePart = (standAlone ? $"*{title}*" : title)
                           + (standAlone && details.ArxivId != null ? $" (arXiv:{details.ArxivId})" : "");
        titlePart += title.EndsWith('?') || title.EndsWith('!') ? "" : ".";

        var parts = new List<string>();
        if (string.IsNullOrEmpty(authors))
        {
            parts.Add(titlePart);
            parts.Add($"({yearText}).");
        }
        else
        {
            parts.Add($"{authors} ({yearText}).");
            parts.Add(titlePart);
        }
        if (!string.IsNullOrEmpty(venuePart)) parts.Add(venuePart);
        bool preprintLink = Regex.IsMatch(link, @"10\.48550/arxiv\.|//arxiv\.org/", RegexOptions.IgnoreCase);
        if (!string.IsNullOrEmpty(link)) parts.Add(!standAlone && preprintLink ? $"Preprint: {link}" : link);

        return new ApaResult(string.Join(" ", parts), venueType, venue, year) { Details = details.IsEmpty && details.EnrichedFrom == null ? null : details };
    }

    private static string JournalLocator(ReferenceDetails d)
    {
        if (d.Volume == null) return d.Pages != null ? $", {d.Pages}" : d.ArticleNumber != null ? $", Article {d.ArticleNumber}" : "";
        return $", *{d.Volume}*" + (d.Issue != null ? $"({d.Issue})" : "")
               + (d.Pages != null ? $", {d.Pages}" : d.ArticleNumber != null ? $", Article {d.ArticleNumber}" : "");
    }

    private static string Comparable(string? s) => Regex.Replace((s ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}]+", "");

    public record TextSpan(string Text, bool Italic);

    public static IReadOnlyList<TextSpan> ItalicSpans(string? citation)
    {
        string text = citation ?? "";
        if (text.Length == 0) return Array.Empty<TextSpan>();
        string[] parts = text.Split('*');
        if (parts.Length % 2 == 0) return new[] { new TextSpan(text.Replace("*", ""), false) };
        var spans = new List<TextSpan>();
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length > 0) spans.Add(new TextSpan(parts[i], i % 2 == 1));
        }
        return spans;
    }

    public static int ExtractYear(string? publishedDate)
    {
        if (string.IsNullOrWhiteSpace(publishedDate)) return 0;
        var match = Regex.Match(publishedDate, @"\b(19\d{2}|20\d{2})\b");
        return match.Success ? int.Parse(match.Groups[1].Value) : 0;
    }

    private static string BuildLink(AcademicPaper paper)
    {
        if (!string.IsNullOrWhiteSpace(paper.Doi))
        {
            string doi = Regex.Replace(paper.Doi.Trim(), @"^(https?://(dx\.)?doi\.org/|doi:)", "", RegexOptions.IgnoreCase);
            doi = Regex.Replace(doi, @"^10\.48550/arxiv\.", "10.48550/arXiv.", RegexOptions.IgnoreCase);
            if (Regex.IsMatch(doi, @"^10\.\d{4,9}/\S+$")) return $"https://doi.org/{doi}";
        }
        if (WebAddress.IsHttp(paper.Url?.Trim()))
            return paper.Url!.Trim();
        return "";
    }

    private static string CleanVenue(string? venue)
    {
        string v = CleanText(venue).Trim().TrimEnd('.');
        if (v.Length == 0) return "";
        if (PlaceholderVenues.Any(p => v.Equals(p, StringComparison.OrdinalIgnoreCase))) return "";
        if (v.StartsWith("arXiv Preprint Repository", StringComparison.OrdinalIgnoreCase)) return "";
        v = Regex.Replace(v, @"\\url\s*\{[^}]*\}|https?://\S+|[{}]", "");
        v = Regex.Replace(v, @"(\s*,)+\s*$|^\s*,\s*", "").Replace(", ,", ",").Trim();
        v = Regex.Replace(v, @",?\s*(19|20)\d{2}\s*$", "").Trim().TrimEnd(',');
        return VenueName(v);
    }

    private static string CleanText(string? text) =>
        Regex.Replace(SourceText(text).Replace("*", ""), @"\s+", " ").Trim();
}
