using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The title of an APA 7 reference in sentence case (#567): the first word and the first after a colon keep a capital,
// words with more than one capital or with digits keep their case, a known proper noun keeps its capital, and a title
// in capitals keeps short non-words such as "AI". The original title stays in the ledger and in
// reference-enrichment.json.
public static partial class ApaCitationBuilder
{
    private static readonly HashSet<string> CommonShortWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "and", "or", "nor", "but", "of", "in", "on", "at", "to", "for", "by", "via", "as", "is", "are", "be",
        "it", "its", "new", "use", "how", "why", "who", "can", "do", "we", "our", "not", "all", "one", "two", "way", "key", "per",
        "off", "out", "up", "vs", "with", "from", "into",
    };

    private static readonly HashSet<string> ProperNouns = new(StringComparer.Ordinal)
    {
        "I", "Python", "Java", "Rust", "Linux", "Android", "Windows", "Excel", "Google", "Microsoft", "Amazon", "Apple", "Meta",
        "Twitter", "Reddit", "Wikipedia", "Mistral", "Claude", "Gemini", "Llama", "Bayesian", "Markov", "Monte", "Carlo",
        "Gaussian", "Boolean", "Euclidean", "Fourier", "Kalman", "Turing", "Nash", "Pareto", "Petri", "English", "European",
        "Europe", "Danish", "Denmark", "German", "Germany", "Chinese", "China", "American", "America", "African", "Africa",
        "Asian", "Asia", "Indian", "India", "British", "Scrum", "Kanban", "Kubernetes", "Docker",
        "Azure", "Unreal", "Ethereum", "Bitcoin", "Covid", "Prisma", "Lego", "Delphi",
    };

    public static string TitleAsGiven(string? raw)
    {
        string title = CleanText(raw).TrimEnd('.');
        if (!title.Any(char.IsLetter)) return title;
        bool capitals = !title.Any(char.IsLower) && title.Count(char.IsLetter) >= 12;
        if (!capitals && !title.Any(char.IsLower)) return title;
        bool startOfSentence = true;
        return Regex.Replace(title, @"[\p{L}\p{N}'’]+|[:?!.—]", m =>
        {
            string w = m.Value;
            if (w.Length == 1 && ":?!.—".Contains(w)) { startOfSentence = true; return w; }
            string word = capitals ? FromCapitals(w) : FromMixedCase(w, startOfSentence);
            if (startOfSentence && char.IsLower(word[0])) word = char.ToUpperInvariant(word[0]) + word[1..];
            startOfSentence = false;
            return word;
        });
    }

    private static string FromCapitals(string w) =>
        w.Any(char.IsDigit) || (w.Length <= 3 && !CommonShortWords.Contains(w)) ? w : w.ToLowerInvariant();

    private static string FromMixedCase(string w, bool startOfSentence)
    {
        if (startOfSentence || w.Any(char.IsDigit) || ProperNouns.Contains(w)) return w;
        bool oneCapital = char.IsUpper(w[0]) && w.Skip(1).All(c => !char.IsLetter(c) || char.IsLower(c));
        return oneCapital ? w.ToLowerInvariant() : w;
    }
}
