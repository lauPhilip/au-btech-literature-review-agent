using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The limits a lean grey literature review puts on its web search (docs/roadmap/grey-review.md): pages changed on or
// after Since and before Before, only the sites in Sites when it names any, and never the sites in ExcludedSites. A
// site is a bare host such as "example.org"; anything else typed in the form is dropped, so a filter can never carry a
// query operator or an address with a path into the search. The form takes at most 25 sites in each list.
public sealed record WebSearchFilter(DateOnly? Since = null, DateOnly? Before = null, IReadOnlyList<string>? Sites = null, IReadOnlyList<string>? ExcludedSites = null)
{
    public const int MaxSites = 25;

    public static readonly WebSearchFilter None = new();

    public IReadOnlyList<string> CleanSites => Clean(Sites);

    public IReadOnlyList<string> CleanExcludedSites => Clean(ExcludedSites);

    public static IReadOnlyList<string> Clean(IEnumerable<string>? sites) =>
        (sites ?? Array.Empty<string>())
            .Select(s => s.Trim().ToLowerInvariant().TrimEnd('/'))
            .Select(s => s.StartsWith("https://") ? s[8..] : s.StartsWith("http://") ? s[7..] : s)
            .Select(s => s.StartsWith("www.") ? s[4..] : s)
            .Where(s => Regex.IsMatch(s, @"^\.?([a-z0-9-]+\.)+[a-z]{2,}$"))
            .Distinct()
            .Take(MaxSites)
            .ToList();
}
