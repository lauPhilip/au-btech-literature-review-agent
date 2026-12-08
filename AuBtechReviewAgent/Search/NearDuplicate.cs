using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Two records of one study whose titles differ by a word or two, such as an arXiv preprint and its published version
// (#1139). The exact checks (identifier, DOI, normalised title) miss them, so one study was included twice and read as
// two studies agreeing. Two records are one study when their titles have at least four words each and share at least
// 80 % of their words, their years are at most one apart (a preprint comes first), and they share an author: the same
// first author's family name, or at least two family names in common, since a source can garble the first name. A
// preprint is a record with an arXiv number or a preprint server as its venue; the published version is kept over it.
public static class NearDuplicate
{
    private const double SharedWords = 0.8;

    private static readonly Regex PreprintVenue = new(@"\b(arxiv|preprint|research square|ssrn|biorxiv|medrxiv|techrxiv|preprints\.org)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool SameStudy(AcademicPaper a, AcademicPaper b)
    {
        var x = Words(a.Title);
        var y = Words(b.Title);
        if (x.Count < 4 || y.Count < 4) return false;
        if (x.Intersect(y).Count() < SharedWords * x.Union(y).Count()) return false;
        int yearA = ApaCitationBuilder.ExtractYear(a.PublishedDate), yearB = ApaCitationBuilder.ExtractYear(b.PublishedDate);
        if (yearA > 0 && yearB > 0 && Math.Abs(yearA - yearB) > 1) return false;
        var familiesA = Families(a.Authors);
        var familiesB = Families(b.Authors);
        if (familiesA.Count == 0 || familiesB.Count == 0) return false;
        return familiesA[0] == familiesB[0] || familiesA.Intersect(familiesB).Count() >= 2;
    }

    public static bool IsPreprint(AcademicPaper paper) =>
        ReferenceDetails.ArxivIdOf(paper.Doi, paper.Id, paper.Url) != null || PreprintVenue.IsMatch(paper.JournalSource ?? "");

    public static List<string> Families(IEnumerable<string>? authors) =>
        (authors ?? Enumerable.Empty<string>()).Select(ApaCitationBuilder.FormatAuthor)
            .Where(a => a.Length > 0 && a != ApaCitationBuilder.EtAl)
            .Select(a => a.Split(',')[0].Trim().ToLowerInvariant()).Where(f => f.Length > 1).Distinct().ToList();

    private static HashSet<string> Words(string? title) =>
        PrismaReviewEngine.NormalizeTitle(title).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
}
