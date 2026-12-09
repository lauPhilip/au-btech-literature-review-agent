using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A sentence left leaning on one the repair removed (issue #1360). In Razaq run 275c4fc9 the repair removed the first
// sentence of the answer to RQ1, and the answer then opened "It was also associated with interpretable reasoning ...";
// the sense check called it readable. Now code finds such a sentence itself: it opens on a word that points back ("It",
// "This", "They", "Also", "However", or "also" in its first words), and the sentence before it in the text before the
// repair is not the one before it now, so its neighbour was removed. A sentence the model wrote that way from the start
// is left to the sense check. A paragraph with such a sentence is rewritten around its supported claims without asking
// the sense check, one-sentence paragraphs included; when the rewrite is kept back, the sentence is left out if the
// paragraph has another, and the log says so. A sentence is traced to its text before the repair through the repairs'
// Before and After.
public static partial class RepairSense
{
    public const string DanglingLeftOut = "dangling sentence left out";

    private static readonly Regex PointsBack = new(
        @"^\s*(?:(?:It|Its|They|Their|Them|These|Those|Such|Also|Moreover|Furthermore|Additionally|Likewise|Similarly|However|Nevertheless|Conversely|Instead)\b|In (?:addition|contrast)\b|By contrast\b|This\b(?!\s+(?:review|systematic review|paper|article)\b)|(?:\S+\s+){1,3}also\b)",
        RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public static bool OpensPointingBack(string sentence) => PointsBack.IsMatch(sentence);

    public static string? DanglingSentence(string paragraph, string earlierText, string field, IReadOnlyList<CitationRepair> repairs)
    {
        var mine = repairs.Where(r => r.Field == field).ToList();
        if (!mine.Any(r => r.Action == "delete")) return null;
        var earlier = Paragraphs(earlierText).Select(p => CitationSupportChecker.SplitSentences(p).ToList()).ToList();
        var now = CitationSupportChecker.SplitSentences(paragraph);
        for (int i = 0; i < now.Count; i++)
        {
            if (!OpensPointingBack(now[i])) continue;
            string origin = Origin(now[i], mine);
            var old = earlier.FirstOrDefault(p => p.Contains(origin));
            if (old == null) continue;
            int at = old.IndexOf(origin);
            if (at == 0) continue;
            string? before = i == 0 ? null : Origin(now[i - 1], mine);
            if (before != old[at - 1]) return now[i];
        }
        return null;
    }

    private static string Origin(string sentence, IReadOnlyList<CitationRepair> repairs)
    {
        string s = sentence;
        for (int step = 0; step < 10; step++)
        {
            var repair = repairs.LastOrDefault(r => r.After.Length > 0 && r.After == s && r.Before != s);
            if (repair == null) break;
            s = repair.Before;
        }
        return s;
    }

    private static string WithoutSentence(string paragraph, string sentence) =>
        string.Join(" ", CitationSupportChecker.SplitSentences(paragraph).Where(s => s != sentence));
}
