using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A list of two that lost its "and" (issue #1342). The abstract of the Razaq run eba2ba51 said "Integrating large
// language models with knowledge graphs structures causal relationships, reduces false alarms.": two things the
// approach does, joined by a comma only. The language edit did not cause it; the front-matter call wrote it so. A
// sentence has the fault when, with markers and brackets taken out, it has exactly one comma and no "and", "or" or
// "nor", its first part has at least three words and does not open on a preposition, a linking word or a participle
// that sets the scene ("In practice, ...", "Using X, ..."), and its second part opens on a verb in "-s" whose next word
// is not a verb (so "..., studies report Y" is a subject and passes). It is a soft send-back in the front matter. The
// check is public for unit tests.
public static partial class ReviewWriter
{
    private static readonly HashSet<string> SceneOpeners = new(StringComparer.OrdinalIgnoreCase)
    {
        "in", "on", "at", "for", "with", "by", "from", "across", "within", "among", "over", "under", "despite", "although",
        "though", "while", "when", "whereas", "if", "because", "since", "as", "after", "before", "unlike", "like", "compared",
        "however", "overall", "together", "thus", "hence", "here", "instead", "still", "moreover", "furthermore", "finally",
        "first", "second", "third", "also", "yet", "so", "beyond", "besides", "notably", "specifically", "importantly",
        "similarly", "conversely", "nevertheless", "nonetheless", "consequently", "accordingly", "meanwhile", "otherwise",
        "rather", "through", "using", "based", "given", "building", "drawing", "taken", "to", "during", "until", "upon",
        "without", "where", "once", "unless", "whether", "even", "apart", "beside", "against", "along", "around", "between",
    };

    private static readonly HashSet<string> NotAVerb = new(StringComparer.OrdinalIgnoreCase)
    {
        "as", "is", "has", "was", "does", "this", "thus", "its", "plus", "across", "less", "unless", "besides", "whereas",
        "always", "perhaps", "sometimes", "nevertheless", "regardless", "towards", "afterwards", "us", "yes", "various",
        "numerous", "previous", "nonetheless", "hers", "theirs", "ours", "upwards", "downwards", "sideways",
    };

    private static readonly HashSet<string> FollowingVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "are", "were", "have", "had", "do", "did", "can", "could", "may", "might", "must", "should", "will", "would",
        "report", "reported", "show", "showed", "shown", "suggest", "suggested", "find", "found", "vary", "varied", "differ",
        "use", "used", "remain", "indicate", "improve", "reduce", "rely", "need", "require", "focus", "describe", "propose",
        "provide", "include", "address", "achieve", "apply", "combine", "compare", "depend", "highlight", "note", "offer",
        "point", "present", "support", "demonstrate", "emphasize", "examine", "explore", "face", "lack", "mention",
        "outperform", "reach", "rise", "rose", "fall", "fell", "increase", "decrease", "stay", "tend", "appear", "seem",
        "also", "often", "still", "rarely", "usually", "typically", "generally", "mostly", "only", "again", "too", "not",
    };

    private static readonly Regex Bracketed = new(@"\s*(?:\[[^\]]*\]|\([^)]*\))", RegexOptions.Compiled);
    private static readonly Regex Joining = new(@"\b(?:and|or|nor)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex SecondPart = new(@"^\s*(\p{Ll}+)\s+([\p{L}-]+)", RegexOptions.Compiled);

    public static string? LostAndProblem(string? text, string part)
    {
        foreach (string sentence in CitationSupportChecker.SplitSentences(text ?? "").Select(s => s.Trim()))
        {
            string plain = Bracketed.Replace(sentence, "");
            if (plain.Count(c => c == ',') != 1 || Joining.IsMatch(plain)) continue;
            int comma = plain.IndexOf(',');
            var first = plain[..comma].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (first.Length < 3 || SceneOpeners.Contains(first[0])) continue;
            if (SecondPart.Match(plain[(comma + 1)..]) is not { Success: true } second) continue;
            string verb = second.Groups[1].Value;
            if (!verb.EndsWith('s') || verb.EndsWith("ss") || verb.EndsWith("us") || verb.EndsWith("is") || NotAVerb.Contains(verb)) continue;
            if (FollowingVerbs.Contains(second.Groups[2].Value)) continue;
            return $"{part}: \"{sentence}\" joins two things with a comma only (\"{first[^1]}, {verb}\"), so it reads as a list that lost its \"and\". " +
                   "Join a list of two with \"and\", or write two sentences.";
        }
        return null;
    }
}
