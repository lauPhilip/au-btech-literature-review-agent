using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// The methods' sentence on how many new records each search string added, in the order the strings were run (issue
// #1338). Run eba2ba51 wrote "the search strings added 87, 83, 87, 87 records not found by an earlier string": the list
// had no "and", and the first string, which has no earlier one, was counted as adding to the others. The first string
// now gets its own clause, and the rest are joined as the methods join the sources. The clause on saturation that
// follows is the caller's.
public static class SearchYieldText
{
    public static string Sentence(IReadOnlyList<int> added)
    {
        if (added.Count == 0) return "";
        string first = $"The first search string found {Number(added[0])} record{(added[0] == 1 ? "" : "s")}";
        if (added.Count == 1) return first;
        if (added.Count == 2) return $"{first}, and the second added {Number(added[1])} not found by the first";
        return $"{first}, and the next ones, in the order they were run, added {Join(added.Skip(1).Select(Number).ToList())} not found by an earlier string";
    }

    private static string Join(IReadOnlyList<string> items) =>
        items.Count == 2 ? $"{items[0]} and {items[1]}" : string.Join(", ", items.Take(items.Count - 1)) + ", and " + items[^1];

    private static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);
}
