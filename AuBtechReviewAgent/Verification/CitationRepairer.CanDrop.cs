using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Whether a citation can be dropped from a sentence without breaking it, decided in code (#782). Not when its marker is
// one the sentence reads through, such as "[6] and [14] show" or "Neither [6] nor [14] examines": removing it would leave
// "and show". Nor when it stands after a word that needs a noun next (NounSlot), even at the end of a clause: "widest in
// [1]." would become "widest in.". Nor before a possessive ("[14]'s harness"), nor at the start of a sentence or after a
// comma when the sentence reads on through it. A marker after a content word is safe to drop ("loops recover [1]." or
// "[1] and fail"), and so is a reference that shares its marker with one that stays ("[3, 5] show" without 3 keeps
// "[5]"), or a marker followed by one that stays and takes its place. Markers just before it that are dropped too are
// passed over when looking for the word before it ("by [1] [2]." without both).
//
// A drop that reads well can still change what the sentence says (#1148), and DropBreaks names why. A sentence that
// pairs its citations with the items of a list ("A, B and C are reported [1], [2] and [3] respectively") would pair the
// rest with the wrong items. A sentence about several sources ("Some studies relied on controlled experiments [1, 2]")
// would rest its plural on one source, as in the El-Attar rerun 983144f1. Both passes then leave the sentence as it is,
// with its verdict, and log the reason.
public static partial class CitationRepairer
{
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
            if (refs.Count == 0 || refs.Any(r => !references.Contains(r))) continue;
            string after = sentence[(m.Index + m.Length)..].TrimStart();
            if (after.Length > 0 && after[0] is '\'' or '’') return false;
            if (after.Length > 0 && after[0] == '[' && !Dropped(after, references)) continue;
            bool readsOn = after.Length > 0 && char.IsLetterOrDigit(after[0]);
            string before = sentence[..m.Index].TrimEnd();
            while (Regex.Match(before, @"\[[^\]]*\]$") is { Success: true } prev && Dropped(prev.Value, references))
                before = before[..prev.Index].TrimEnd();
            string word = Regex.Match(before, @"(\p{L}+)$").Groups[1].Value;
            if (NounSlot.Contains(word) || (readsOn && (before.Length == 0 || before.EndsWith(',')))) return false;
        }
        return true;
    }

    private static readonly Regex Respectively = new(@"\brespectively\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SeveralSources = new(
        @"^(?:studies|papers|sources|articles|reviews)\b|\b(?:some|several|many|multiple|two|three|four|both|these|those|other|most|all)\s+(?:of\s+the\s+)?(?:[\p{L}-]+\s+)?(?:studies|papers|sources|articles|reviews|works)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? DropBreaks(string sentence, IReadOnlyCollection<int> references)
    {
        var left = CitationSupportChecker.ReferencesIn(sentence).Where(r => !references.Contains(r)).ToList();
        if (left.Count == 0) return null;
        if (Respectively.IsMatch(sentence))
            return "The sentence pairs its citations with the items of a list (\"respectively\"), so dropping one would pair the rest with the wrong items; the sentence is unchanged and keeps its verdict.";
        if (left.Count == 1 && SeveralSources.IsMatch(Regex.Replace(sentence, "\"[^\"]*\"|“[^”]*”", "")))
            return "The sentence speaks of several sources, and dropping the citation would leave that plural on one source; the sentence is unchanged and keeps its verdict.";
        return null;
    }

    private static bool Dropped(string text, IReadOnlyCollection<int> references)
    {
        var marker = Regex.Match(text, @"^\[(\d+(?:\s*[,–-]\s*\d+)*)\]");
        var refs = marker.Success ? CitationSupportChecker.ReferencesIn(marker.Value) : new List<int>();
        return refs.Count > 0 && refs.All(r => references.Contains(r));
    }
}
