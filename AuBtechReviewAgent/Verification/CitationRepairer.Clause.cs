// Dropping a citation must not leave the claim it alone backed in the sentence (issue #1194). In the Tasarsu rerun
// 8a46657a the repair dropped [11] "while preserving the sentence", and "... or a hybrid of proximal policy optimization
// and bidirectional ant colony optimization in air traffic management systems" then read as the earlier source's. A
// dropped marker orphans a clause when another marker of the sentence stays, the marker stands alone (none of its
// references stays), and the words since the previous marker number at least OrphanWords. Such a clause is cut with its
// marker when it opens after a previous marker on a comma or semicolon (", or a hybrid ... [11]"), and a first clause
// is cut with the comma or semicolon and joining word after its marker ("Loops recover from faults [1], and agents log
// calls [2]." becomes "Agents log calls [2]."), so the sentence keeps what its other citations back. When it cannot be cut, DropCitations returns null: the first pass leaves the
// sentence for the second, and the second removes the whole sentence, since no other citation backs that clause.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

public static partial class CitationRepairer
{
    public const int OrphanWords = 4;

    private static readonly Regex Marker = new(@"\[(\d+(?:\s*[,–-]\s*\d+)*)\]", RegexOptions.Compiled);

    private static readonly Regex ClauseOpening = new(@"^\s*[,;]\s+", RegexOptions.Compiled);

    private static readonly Regex ClauseJoin = new(@"^\s*[,;]\s+(?:(?:and|but|or|while|whereas)\s+)?(?=\p{L})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? DropCitations(string sentence, IReadOnlyCollection<int> references)
    {
        var markers = Marker.Matches(sentence).Cast<Match>().ToList();
        bool othersStay = markers.Any(m => CitationSupportChecker.ReferencesIn(m.Value).Any(r => !references.Contains(r)));
        var cuts = new List<(int Start, int End)>();
        int leading = 0;
        if (othersStay)
            for (int i = markers.Count - 1; i >= 0; i--)
            {
                var refs = CitationSupportChecker.ReferencesIn(markers[i].Value);
                if (refs.Count == 0 || refs.Any(r => !references.Contains(r))) continue;
                int start = i == 0 ? 0 : markers[i - 1].Index + markers[i - 1].Length;
                string clause = sentence[start..markers[i].Index];
                if (Regex.Matches(clause, @"\p{L}+").Count < OrphanWords) continue;
                int end = markers[i].Index + markers[i].Length;
                if (i > 0 && ClauseOpening.IsMatch(clause)) cuts.Add((start, end));
                else if (i == 0 && ClauseJoin.Match(sentence[end..]) is { Success: true } join) leading = end + join.Length;
                else return null;
            }
        var kept = new StringBuilder();
        int at = leading;
        foreach (var (start, end) in cuts.OrderBy(c => c.Start))
        {
            kept.Append(sentence, at, start - at);
            at = end;
        }
        kept.Append(sentence, at, sentence.Length - at);
        if (leading > 0 && kept.Length > 0) kept[0] = char.ToUpperInvariant(kept[0]);
        string result = kept.ToString();
        result = references.Aggregate(result, RemoveReference);
        return Regex.Replace(result, @"\s+([.,;:!?])", "$1");
    }
}
