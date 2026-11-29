using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

public static partial class CitationRepairer
{
    /// <summary>
    /// Can these references be dropped without breaking the sentence? Not when it is a marker of its own that the
    /// sentence reads through, such as "[6] and [14] show" or "Neither [6] nor [14] examines": removing it would leave
    /// "and show". Nor when it stands after a word that needs a noun next, even at the end of a clause: "widest in [1]."
    /// would become "widest in." (#782). A marker after a content word is safe to drop ("loops recover [1]." or "[1] and
    /// fail"), and so is a reference that shares its marker with one that stays ("[3, 5] show" without 3 keeps "[5]").
    /// </summary>
    private static readonly HashSet<string> NounSlot = new(StringComparer.OrdinalIgnoreCase)
    {
        "and", "or", "nor", "neither", "either", "both", "whereas", "while", "but", "than", "unlike", "like", "as", "by", "from",
        "in", "of", "with", "to", "for", "between", "whether", "although", "though", "since", "because", "where", "when",
    };

    public static bool CanDrop(string sentence, IReadOnlyCollection<int> references)
    {
        foreach (Match m in Regex.Matches(sentence, @"\[(\d+(?:\s*[,–-]\s*\d+)*)\]"))
        {
            var refs = CitationSupportChecker.ReferencesIn(m.Value);
            if (refs.Count == 0 || refs.Any(r => !references.Contains(r))) continue; // the marker keeps a reference
            string after = sentence[(m.Index + m.Length)..].TrimStart();
            if (after.Length > 0 && after[0] is '\'' or '’') return false;                               // "[14]'s harness"
            if (after.Length > 0 && after[0] == '[' && !Dropped(after, references)) continue;          // the next marker takes its place
            bool readsOn = after.Length > 0 && char.IsLetterOrDigit(after[0]);
            string before = sentence[..m.Index].TrimEnd();
            while (Regex.Match(before, @"\[[^\]]*\]$") is { Success: true } prev && Dropped(prev.Value, references))
                before = before[..prev.Index].TrimEnd();                                           // "by [1] [2]." without both
            string word = Regex.Match(before, @"(\p{L}+)$").Groups[1].Value;
            // The marker stands where a name would: after a word that needs a noun next, or, when the sentence reads on
            // through it, at the start or after a comma.
            if (NounSlot.Contains(word) || (readsOn && (before.Length == 0 || before.EndsWith(',')))) return false;
        }
        return true;
    }

    private static bool Dropped(string text, IReadOnlyCollection<int> references)
    {
        var marker = Regex.Match(text, @"^\[(\d+(?:\s*[,–-]\s*\d+)*)\]");
        var refs = marker.Success ? CitationSupportChecker.ReferencesIn(marker.Value) : new List<int>();
        return refs.Count > 0 && refs.All(r => references.Contains(r));
    }
}
