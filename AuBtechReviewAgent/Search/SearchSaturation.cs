using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// A simple saturation check for the search. The strings are taken in the order they ran, and for each one the records no
// earlier string had found are counted (by identifier, DOI or normalised title, as in duplicate removal); a record found
// by two sources for the same string counts once. When the last strings add little (below LowShare), more phrasings are
// unlikely to find much more; when the last one still adds a lot, a further string or citation chaining may be worth it.
// It says nothing about databases that were not searched. A last string that retrieved one record, which was new, is too
// small to judge, and a string whose every record is new never counts as saturated (run b0ead76c, issue #964). Failed
// counts the sources whose every search for the string failed, so the methods do not say it ran against all (#1164).
public sealed record SearchStringYield(string SearchString, int Searches, int Retrieved, int New, int Failed = 0);

public static class SearchSaturation
{
    public const double LowShare = 0.10;

    public static List<SearchStringYield> Compute(IReadOnlyList<string> searchStrings, IEnumerable<(int StringIndex, IReadOnlyList<AcademicPaper> Papers)> passes,
        IEnumerable<int>? failedSearches = null)
    {
        var failed = (failedSearches ?? Enumerable.Empty<int>()).GroupBy(i => i).ToDictionary(g => g.Key, g => g.Count());
        var bySearchString = passes
            .Where(r => r.StringIndex >= 0 && r.StringIndex < searchStrings.Count)
            .GroupBy(r => r.StringIndex)
            .ToDictionary(g => g.Key, g => (Searches: g.Count(), Papers: g.SelectMany(r => r.Papers).ToList()));

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var yields = new List<SearchStringYield>();
        for (int i = 0; i < searchStrings.Count; i++)
        {
            var (searches, papers) = bySearchString.TryGetValue(i, out var run) ? run : (0, new List<AcademicPaper>());
            int fresh = 0;
            var thisString = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var paper in papers)
            {
                var keys = Keys(paper).ToList();
                if (keys.Count == 0) continue;
                bool knownBefore = keys.Any(seen.Contains);
                bool countedHere = keys.Any(thisString.Contains);
                if (!knownBefore && !countedHere) fresh++;
                foreach (var key in keys) thisString.Add(key);
            }
            foreach (var key in thisString) seen.Add(key);
            yields.Add(new SearchStringYield(searchStrings[i], searches, papers.Count, fresh, failed.GetValueOrDefault(i)));
        }
        return yields;
    }

    private static IEnumerable<string> Keys(AcademicPaper paper)
    {
        if (!string.IsNullOrWhiteSpace(paper.Id)) yield return "id:" + paper.Id;
        if (Doi.Normalize(paper.Doi) is { } doi) yield return "doi:" + doi;
        string title = PrismaReviewEngine.NormalizeTitle(paper.Title);
        if (title.Length > 0) yield return "title:" + title;
    }

    public const string TooSmall = "The search is too small to tell whether it has settled";

    public static string? Hint(IReadOnlyList<SearchStringYield> yields)
    {
        var ran = yields.Where(y => y.Searches > 0).ToList();
        if (ran.Count < 2) return null;
        var last = ran[^1];
        int total = yields.Sum(y => y.New);
        if (total == 0) return null;
        string records(int n) => n == 1 ? "1 new record" : $"{n} new records";
        string earlier = string.Join(", ", ran.Take(ran.Count - 1).Select(y => y.New));
        int notRun = yields.Count - ran.Count;
        string skipped = notRun == 0 ? ""
            : notRun == 1 ? " The remaining string was not needed because every source had already filled its cap."
            : $" The remaining {notRun} strings were not needed because every source had already filled its cap.";
        string head = $"The last search string added {records(last.New)} (of {last.Retrieved} retrieved); the earlier ones added {earlier}.";
        if (last.Retrieved == 0) return $"The last search string retrieved nothing; the earlier ones added {earlier} new records.{skipped}";
        int little = Math.Max(1, (int)Math.Floor(last.Retrieved * LowShare));
        if (last.Retrieved == 1 && last.New == 1)
            return head + $" {TooSmall}: the last string retrieved only one record, and it was new." + skipped;
        return last.New <= little
            ? head + " The search is close to saturation: more phrasings of the same question are unlikely to find much more." + skipped
            : head + " The search has not settled yet: another phrasing or citation chaining may find further studies." + skipped;
    }
}
