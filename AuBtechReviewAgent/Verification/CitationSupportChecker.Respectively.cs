// A sentence that pairs a list with its citations by "respectively" attributes one item to each citation (issue #1148).
// In the Tasarsu rerun 26fb8662 "Municipal sewage treatment, flexible job shop scheduling ..., and job shops with
// material handling robots are reported [14, 15, 13], respectively" lost [15] and [13], because each citation was judged
// against the whole list. When the items before the first marker number as many as the references, in the order the
// markers give them, each reference is judged on its own item, with the sentence given for context.
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

public static partial class CitationSupportChecker
{
    private static readonly Regex Respectively = new(@"\brespectively\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ListSeparator = new(@",\s*(?:(?:and|or)\s+)?|\s+(?:and|or)\s+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? RespectivelyItem(string sentence, int reference)
    {
        if (!Respectively.IsMatch(sentence)) return null;
        var markers = MarkerPattern.Matches(sentence).Cast<Match>().ToList();
        if (markers.Count == 0) return null;
        var order = markers.SelectMany(m => m.Groups[1].Value.Split(',').SelectMany(p => ReferencesIn($"[{p.Trim()}]"))).ToList();
        if (order.Count < 2 || order.Distinct().Count() != order.Count) return null;
        var items = ListSeparator.Split(sentence[..markers[0].Index]).Select(i => i.Trim()).Where(i => i.Length > 0).ToList();
        int k = order.IndexOf(reference);
        if (items.Count != order.Count || k < 0) return null;
        string plain = Regex.Replace(Regex.Replace(MarkerPattern.Replace(sentence, ""), @"\s{2,}", " "), @"\s+([.,;:])", "$1").Trim();
        return $"{items[k]} (one item of the list the sentence pairs with its citations respectively: \"{plain}\")";
    }
}
