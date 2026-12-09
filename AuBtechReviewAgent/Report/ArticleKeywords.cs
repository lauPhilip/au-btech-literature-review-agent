using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The keywords on the front page of a printed report, derived in code from what the run recorded, with no model call.
// The rule, also on wiki page 06: the protocol's topic comes first; then a theme name and a search-string phrase take
// turns, so the keywords say both what was looked for and what was found. A search string is split into phrases at its
// Boolean operators, brackets, commas and semicolons, and loses its quotes, wildcards and field tags. A phrase is kept
// when it has one to five words and is not only stop words; a phrase from a search string is kept only when it has at
// most three words, because a longer one is a whole sentence of search terms ("LLM agent development frameworks"), not
// a keyword. A topic phrase or theme name of more than five words gives its key noun phrase instead (#1116): the words
// before its first qualifying word ("for", "via", "in", "with" and the like) or colon, and when those are still more
// than five words, each part of them between "and" and "or" ("LLM-KG Integration for Enhanced Fault Diagnosis" gives
// "LLM-KG integration"). A search-string phrase is not shortened. A phrase is dropped when it repeats one already kept,
// word for word or inside it (ignoring case and a plural "s"). At most Max are kept; a run with few themes and one
// search string has fewer than Min, and the front page shows what there is rather than inventing more. A word keeps its capitals when it is an acronym or a name with a
// digit (AI, LLMs, GPT-4, RTW-A); a capital at the start of each part of a hyphenated title-case word ("Agent-Level")
// is not an acronym (#746).
//
// The topic's own subject is kept (#1191): a long topic phrase also offers each phrase of two to five words that follows
// "for" or "in" up to the next qualifying word, so "large language models and knowledge graphs for fault diagnosis in
// industry" keeps "fault diagnosis". A part split off at "and" or "or" that opens on a word that only modifies
// ("few-shot", "zero-shot", "enhanced"), and so has lost the noun it shared with its neighbour, is not kept. A keyword
// that a later one contains is dropped, and the later one takes its place.
//
// The review's subject is always offered, and a reader can search on every keyword (#1301). "Of" marks a subject too, so
// "economic feasibility and farmers' adoption of battery electric tractors" keeps "battery electric tractors". A theme
// name made of the words of any review ("challenges and future directions", "adoption barriers and motivations",
// "model performance and accuracy configurations") names no concept and is not offered. A search-string phrase of more
// than three words gives its parts between qualifying and joining words, each of two or three words or an acronym
// ("artificial intelligence in SIEM and SOAR" gives "artificial intelligence", "SIEM" and "SOAR", but "in industry"
// gives nothing); a phrase with no such word is still left out. A "to" after a noun that takes an infinitive
// ("willingness to pay", "intention to use") is part of the phrase, not a qualifier, so "willingness to pay electric
// tractors" gives no keyword instead of "pay electric tractors" (#1491).
public static class ArticleKeywords
{
    public const int Min = 4;
    public const int Max = 7;
    private const int MaxWords = 5;
    private const int MaxSearchWords = 3;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
    private static readonly Regex Separators = new(@"(?:^|\s+)(?:AND\s+NOT|AND|OR|NOT)\s+|[()\[\]{};,|]", RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex FieldTag = new(@"\b[A-Z][A-Z-]{2,}\s*(?=\()|\b[a-z]{2,}:", RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex Junk = new(@"[""“”*?~^]", RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex Space = new(@"\s+", RegexOptions.CultureInvariant, Timeout);

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "and", "the", "of", "for", "in", "on", "to", "with", "by", "or", "not", "at", "from", "as", "is", "are", "how", "what", "which",
    };

    private static readonly HashSet<string> Qualifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        "for", "via", "in", "with", "through", "using", "on", "to", "by", "from", "across", "within", "into", "under", "toward",
        "towards", "at", "among", "between", "against", "during", "beyond",
    };

    private static readonly HashSet<string> Joins = new(StringComparer.OrdinalIgnoreCase) { "and", "or", "&" };

    private static readonly HashSet<string> SubjectMarkers = new(StringComparer.OrdinalIgnoreCase) { "for", "in", "of" };

    private static readonly HashSet<string> GenericWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "challenge", "challenges", "direction", "directions", "future", "barrier", "barriers", "motivation", "motivations", "condition",
        "conditions", "accuracy", "configuration", "configurations", "benefit", "benefits", "limitation",
        "limitations", "trend", "trends", "issue", "issues", "overview", "factor", "factors", "approach", "approaches", "implication",
        "implications", "opportunity", "opportunities", "outcome", "outcomes", "consideration", "considerations", "perspective",
        "perspectives", "gap", "gaps",
    };

    internal static bool Generic(string phrase) => Space.Split(phrase.Trim()).Any(GenericWords.Contains);

    private static readonly HashSet<string> ModifierOnly = new(StringComparer.OrdinalIgnoreCase)
    {
        "enhanced", "improved", "novel", "emerging", "current", "recent", "potential", "various", "different", "few", "many", "several",
    };

    private static readonly HashSet<string> ModifierEnds = new(StringComparer.OrdinalIgnoreCase)
    {
        "shot", "based", "driven", "level", "aware", "specific", "oriented", "scale", "free", "like", "wide", "centric", "enabled", "powered",
    };

    internal static bool OnlyModifies(string word) => ModifierOnly.Contains(word) || (word.Contains('-') && ModifierEnds.Contains(word.Split('-')[^1]));

    public static IReadOnlyList<string> From(string? topic, IEnumerable<string>? searchStrings, IEnumerable<string>? themes)
    {
        var kept = new List<string>();
        var keys = new List<string>();
        void Offer(string phrase, int maxWords)
        {
            if (kept.Count >= Max) return;
            string shown = Shown(phrase, maxWords);
            if (shown.Length == 0) return;
            string key = " " + Key(shown) + " ";
            if (keys.Any(k => k.Contains(key, StringComparison.Ordinal))) return;
            int inside = keys.FindIndex(k => key.Contains(k, StringComparison.Ordinal));
            if (inside >= 0)
            {
                kept[inside] = shown;
                keys[inside] = key;
                for (int j = keys.Count - 1; j > inside; j--)
                    if (key.Contains(keys[j], StringComparison.Ordinal)) { kept.RemoveAt(j); keys.RemoveAt(j); }
                return;
            }
            kept.Add(shown);
            keys.Add(key);
        }

        foreach (var phrase in Phrases(topic).SelectMany(p => KeyPhrases(p).Concat(SubjectPhrases(p)))) Offer(phrase, MaxWords);
        var themeList = (themes ?? Array.Empty<string>()).Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
        var stringPhrases = (searchStrings ?? Array.Empty<string>()).SelectMany(Phrases).ToList();
        for (int i = 0; i < Math.Max(themeList.Count, stringPhrases.Count) && kept.Count < Max; i++)
        {
            if (i < themeList.Count) foreach (var phrase in KeyPhrases(themeList[i]).Where(p => !Generic(p))) Offer(phrase, MaxWords);
            if (i < stringPhrases.Count) foreach (var phrase in SearchParts(stringPhrases[i])) Offer(phrase, MaxSearchWords);
        }
        return kept;
    }

    public static IEnumerable<string> Phrases(string? searchString)
    {
        if (string.IsNullOrWhiteSpace(searchString)) yield break;
        string text = FieldTag.Replace(searchString, " ");
        foreach (var part in Separators.Split(text))
        {
            string phrase = Space.Replace(Junk.Replace(part, " "), " ").Trim();
            if (phrase.Length > 0) yield return phrase;
        }
    }

    public static IEnumerable<string> KeyPhrases(string phrase)
    {
        var words = Space.Split(Junk.Replace(phrase, " ").Trim()).Where(w => w.Length > 0).ToList();
        if (words.Count <= MaxWords)
        {
            yield return phrase;
            yield break;
        }
        int cut = Enumerable.Range(1, words.Count - 1).FirstOrDefault(i => Qualifiers.Contains(words[i]) || words[i - 1].EndsWith(':'));
        var head = words.Take(cut > 0 ? cut : words.Count).Select(w => w.TrimEnd(':')).Where(w => w.Length > 0).ToList();
        if (head.Count <= MaxWords)
        {
            yield return string.Join(' ', head);
            yield break;
        }
        var part = new List<string>();
        foreach (var word in head.Append("and"))
        {
            if (!Joins.Contains(word))
            {
                part.Add(word);
                continue;
            }
            if (part.Count > 0 && !OnlyModifies(part[0])) yield return string.Join(' ', part);
            part.Clear();
        }
    }

    public static IEnumerable<string> SearchParts(string phrase)
    {
        var words = Space.Split(Junk.Replace(phrase, " ").Trim()).Where(w => w.Length > 0).ToList();
        if (words.Count <= MaxSearchWords)
        {
            yield return phrase;
            yield break;
        }
        var part = new List<string>();
        foreach (var word in words.Append("and"))
        {
            if (!Qualifiers.Contains(word) && !Joins.Contains(word) && !word.Equals("of", StringComparison.OrdinalIgnoreCase)
                || Infinitive(part, word))
            {
                part.Add(word);
                continue;
            }
            if (part.Count is > 0 and <= MaxSearchWords && (part.Count > 1 || part[0].All(c => !char.IsLower(c))) && !OnlyModifies(part[0]))
                yield return string.Join(' ', part);
            part.Clear();
        }
    }

    private static readonly HashSet<string> TakesInfinitive = new(StringComparer.OrdinalIgnoreCase)
    {
        "willingness", "intention", "intentions", "intent", "readiness", "ability", "propensity", "decision", "motivation", "right",
    };

    private static bool Infinitive(List<string> before, string word) =>
        word.Equals("to", StringComparison.OrdinalIgnoreCase) && before.Count > 0 && TakesInfinitive.Contains(before[^1]);

    public static IEnumerable<string> SubjectPhrases(string phrase)
    {
        var words = Space.Split(Junk.Replace(phrase, " ").Trim()).Where(w => w.Length > 0).ToList();
        if (words.Count <= MaxWords) yield break;
        for (int i = 1; i < words.Count; i++)
        {
            if (!SubjectMarkers.Contains(words[i])) continue;
            var after = words.Skip(i + 1).TakeWhile(w => !Qualifiers.Contains(w) && !Joins.Contains(w)).ToList();
            if (after.Count is >= 2 and <= MaxWords && !after.Any(StopWords.Contains) && !OnlyModifies(after[0])) yield return string.Join(' ', after);
        }
    }

    internal static bool KeepsCapitals(string word) => word.Any(char.IsDigit) || word.Split('-').Any(part => part.Count(char.IsUpper) > 1);

    private static string Shown(string phrase, int maxWords)
    {
        var words = Space.Split(Junk.Replace(phrase, " ").Trim()).Where(w => w.Length > 0).ToList();
        if (words.Count == 0 || words.Count > maxWords || words.All(StopWords.Contains)) return "";
        if (words.Sum(w => w.Length) < 3) return "";
        return string.Join(' ', words.Select(w => KeepsCapitals(w) ? w : w.ToLowerInvariant()));
    }

    private static string Key(string shown) =>
        string.Join(' ', shown.ToLowerInvariant().Split(' ').Select(w => w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss", StringComparison.Ordinal) ? w[..^1] : w));
}
