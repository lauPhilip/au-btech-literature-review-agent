using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Venue strings that are not a plain journal or proceedings name. Some arXiv journal references put a whole citation in
// the venue field, with the authors, the work's own title, the proceedings, date, place and pages (#678). Such a venue
// is recognised by holding the title, and the reference takes the proceedings or book named after its last "In ",
// without the date, place and pages, plus the pages it gave; when nothing follows the title the venue is empty, so the
// reference does not print the citation a second time. A venue that only repeats the title is a book that stands alone,
// which Build handles. A venue naming a book series is replaced by a chapter's book, written as APA 7 (10.3) asks: "In
// A. Awad & D. Al Ahmari (Eds.), *Book title* (pp. 161–182). Publisher.", with editors' initials before the surname,
// the book title in sentence case, and "In" going straight to the title when there are no editors.
//
// A venue name is tidied before it is printed (#1160, #1175): a bracketed self-description ("( Peer reviewed High
// Impact Journal )") is removed and padded brackets are closed up, a name with no capital at all ("neural information
// processing systems") is set in title case, and a name a service is known to garble ("Proceedings of the conference.
// Association for Computational Linguistics. Meeting") is written as the venue calls itself. A journal whose name starts
// with "Proceedings of" (PNAS, Proceedings of the IEEE, of the Royal Society) is a journal, not a proceedings volume.
public static partial class ApaCitationBuilder
{
    private static readonly Regex TrailingPages = new(@"\(\s*pp?\.?\s*(?<pages>\d+(?:\s*[-–]+\s*\d+)?)\s*\)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex DateAndPlace = new(
        @",\s*(?:(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?\s+\d|(?:19|20)\d{2}\b).*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex InMarker = new(@"(?:^|[.\s])In\s+", RegexOptions.Compiled);

    public static bool HoldsCitation(string venue, string title)
    {
        string v = Comparable(venue), t = Comparable(title);
        return t.Length >= 10 && v.Length > t.Length && v.Contains(t, StringComparison.Ordinal);
    }

    public static (string Venue, string? Pages) VenueFromCitation(string venue, string title)
    {
        var marker = InMarker.Match(venue);
        Match? last = null;
        for (; marker.Success; marker = marker.NextMatch()) last = marker;
        if (last == null) return ("", null);
        string rest = venue[(last.Index + last.Length)..].Trim();
        if (Comparable(rest).Contains(Comparable(title), StringComparison.Ordinal)) return ("", null);
        string? pages = null;
        var p = TrailingPages.Match(rest);
        if (p.Success)
        {
            pages = ReferenceDetails.PageRange(p.Groups["pages"].Value);
            rest = rest[..p.Index];
        }
        rest = DateAndPlace.Replace(rest, "").Trim().TrimEnd(',', '.', ' ');
        return (rest, pages);
    }

    private static readonly Regex SelfDescription = new(
        @"\s*\(\s*[^()]*\b(?:peer[- ]?reviewed|refereed|high impact|impact factor|indexed|ugc|approved|open access)\b[^()]*\)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex JournalProceedings = new(
        @"^Proceedings of the (?:National Academy of Sciences|IEEE\b|Royal Society|American Mathematical Society|Japan Academy)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Dictionary<string, string> GarbledVenues = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Proceedings of the conference. Association for Computational Linguistics. Meeting"] =
            "Proceedings of the Annual Meeting of the Association for Computational Linguistics",
        ["Proceedings of the conference - Association for Computational Linguistics. Meeting"] =
            "Proceedings of the Annual Meeting of the Association for Computational Linguistics",
    };

    private static readonly HashSet<string> MinorWords = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "and", "or", "of", "in", "on", "at", "to", "for", "by", "with", "from",
    };

    public static string VenueName(string venue)
    {
        string v = SelfDescription.Replace(venue, "");
        v = Regex.Replace(v, @"\(\s+", "(");
        v = Regex.Replace(v, @"\s+\)", ")").Trim();
        if (GarbledVenues.TryGetValue(v.TrimEnd('.'), out var known)) return known;
        if (!v.Any(char.IsLetter) || v.Any(char.IsUpper)) return v;
        int i = 0;
        return Regex.Replace(v, @"\p{L}+", m => i++ > 0 && MinorWords.Contains(m.Value) ? m.Value
            : char.ToUpperInvariant(m.Value[0]) + m.Value[1..]);
    }

    public static bool IsJournalNamedProceedings(string venue) => JournalProceedings.IsMatch(venue);

    public static bool IsBookSeries(string? venue) => BookPattern.IsMatch(venue ?? "");

    private static string ChapterPart(string book, ReferenceDetails d)
    {
        string pages = d.Pages != null ? $" ({(d.Pages.Contains('\u2013') ? "pp." : "p.")} {d.Pages})" : "";
        string part = $"In {EditorList(d.Editors)}*{TitleAsGiven(book)}*{pages}.";
        if (!string.IsNullOrWhiteSpace(d.Publisher)) part += $" {CleanText(d.Publisher).TrimEnd('.')}.";
        return part;
    }

    private static string EditorList(IReadOnlyList<string>? raw)
    {
        var names = (raw ?? Array.Empty<string>()).Select(FormatAuthor).Where(n => n.Length > 0 && n != EtAl)
            .Select(n => n.Split(", ", 2) is [var family, var initials] ? $"{initials} {family}" : n).ToList();
        if (names.Count == 0) return "";
        string list = names.Count switch
        {
            1 => names[0],
            2 => $"{names[0]} & {names[1]}",
            _ => string.Join(", ", names.Take(names.Count - 1)) + ", & " + names[^1],
        };
        return $"{list} ({(names.Count == 1 ? "Ed." : "Eds.")}), ";
    }
}
