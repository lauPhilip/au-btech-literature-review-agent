using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The title of an APA 7 reference in sentence case (#567): the first word and the first after a colon keep a capital,
// words with more than one capital or with digits keep their case, a known proper noun keeps its capital, and a title
// in capitals keeps short non-words such as "AI". The original title stays in the ledger and in
// reference-enrichment.json.
//
// A title the source already wrote in sentence case keeps every capital it gave in the middle (#1200): when fewer than
// half of its longer words after the first start with one capital, those capitals are names ("Java, Indonesia",
// "Mekong Delta"), not title case, and are kept. In a title-case or all-capitals title, a word is lowered unless
// it is a known proper noun: the list holds tools, methods, countries, regions and nationalities, and a hyphenated word
// keeps the capital of a part on the list ("Sub-Saharan" gives "sub-Saharan").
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
        "Azure", "Unreal", "Ethereum", "Bitcoin", "Covid", "Prisma", "Lego", "Delphi", "Saharan", "Sahara", "Arctic",
        "Antarctic", "Atlantic", "Pacific", "Mediterranean", "Baltic", "Nordic", "Scandinavian", "Scandinavia", "Balkan",
        "Balkans", "Latin", "Caribbean", "Arab", "Arabic", "Middle", "East", "Eastern", "Western", "Northern", "Southern",
        "Dutch", "Netherlands", "Holland", "France", "French", "Spain", "Spanish", "Italy", "Italian", "Portugal",
        "Portuguese", "Greece", "Greek", "Sweden", "Swedish", "Norway", "Norwegian", "Finland", "Finnish", "Iceland",
        "Icelandic", "Poland", "Polish", "Austria", "Austrian", "Swiss", "Switzerland", "Belgium", "Belgian", "Ireland",
        "Irish", "Britain", "UK", "Scotland", "Scottish", "Wales", "Welsh", "Russia", "Russian", "Ukraine", "Ukrainian",
        "Turkey", "Turkish", "Japan", "Japanese", "Korea", "Korean", "Taiwan", "Taiwanese", "Vietnam", "Vietnamese",
        "Thailand", "Thai", "Malaysia", "Malaysian", "Indonesia", "Indonesian", "Philippines", "Filipino", "Singapore",
        "Pakistan", "Pakistani", "Bangladesh", "Bangladeshi", "Nepal", "Sri", "Lanka", "Iran", "Iranian", "Iraq", "Israel",
        "Israeli", "Saudi", "Arabia", "Egypt", "Egyptian", "Nigeria", "Nigerian", "Kenya", "Kenyan", "Ghana", "Ethiopia",
        "Ethiopian", "Tanzania", "Uganda", "Rwanda", "Morocco", "Moroccan", "Tunisia", "Algeria", "Brazil", "Brazilian",
        "Mexico", "Mexican", "Argentina", "Chile", "Chilean", "Colombia", "Peru", "Canada", "Canadian", "Australia",
        "Australian", "Zealand", "Hong", "Kong", "Hungary", "Hungarian", "Czech", "Romania", "Romanian",
        "Bulgaria", "Serbia", "Croatia", "Slovenia", "Estonia", "Latvia", "Lithuania", "Cyprus", "Malta", "Luxembourg",
        "Sumatra", "Bali", "Borneo", "Bengal", "Punjab", "Kerala", "Beijing", "Shanghai", "London", "Paris",
        "Berlin", "Copenhagen", "Aarhus", "Amsterdam", "Rotterdam", "Tokyo", "Seoul", "Delhi", "Mumbai", "Jakarta",
        "Lagos", "Nairobi", "Texas", "California", "Florida", "Alaska", "Hawaii", "Amazonian", "Andes", "Himalaya",
        "Himalayan", "Alps", "Alpine", "Bavaria", "Bavarian", "Flanders", "Catalonia", "Catalan", "Persian", "Hindi",
        "Mandarin", "Muslim", "Islamic", "Christian", "Jewish", "Hindu", "Buddhist", "Indigenous", "Maori", "Sami",
    };

    public static string TitleAsGiven(string? raw)
    {
        string title = CleanText(raw).TrimEnd('.');
        if (!title.Any(char.IsLetter)) return title;
        bool capitals = !title.Any(char.IsLower) && title.Count(char.IsLetter) >= 12;
        if (!capitals && !title.Any(char.IsLower)) return title;
        bool keepCapitals = !capitals && WrittenInSentenceCase(title);
        bool startOfSentence = true;
        return Regex.Replace(title, @"[\p{L}\p{N}'’]+|[:?!.—]", m =>
        {
            string w = m.Value;
            if (w.Length == 1 && ":?!.—".Contains(w)) { startOfSentence = true; return w; }
            string word = capitals ? FromCapitals(w) : keepCapitals ? w : FromMixedCase(w, startOfSentence);
            if (startOfSentence && char.IsLower(word[0])) word = char.ToUpperInvariant(word[0]) + word[1..];
            startOfSentence = false;
            return word;
        });
    }

    private static bool WrittenInSentenceCase(string title)
    {
        var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(w => w.Trim(':', ',', ';', '?', '!', '.', '(', ')', '"', '\'', '‘', '’', '“', '”'))
            .Where(w => w.Length >= 4 && char.IsLetter(w[0]) && !w.Any(char.IsDigit))
            .Where(w => !ProperNouns.Contains(w) && w.Split('-').All(p => p.Skip(1).All(c => !char.IsLetter(c) || char.IsLower(c))))
            .ToList();
        int capitalised = words.Count(w => char.IsUpper(w[0]));
        return words.Count > 0 && capitalised * 2 < words.Count;
    }

    private static string FromCapitals(string w)
    {
        string name = char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant();
        if (w.Length > 1 && ProperNouns.Contains(name)) return name;
        return w.Any(char.IsDigit) || (w.Length <= 3 && !CommonShortWords.Contains(w)) ? w : w.ToLowerInvariant();
    }

    private static string FromMixedCase(string w, bool startOfSentence)
    {
        if (startOfSentence || w.Any(char.IsDigit) || ProperNouns.Contains(w)) return w;
        bool oneCapital = char.IsUpper(w[0]) && w.Skip(1).All(c => !char.IsLetter(c) || char.IsLower(c));
        return oneCapital ? w.ToLowerInvariant() : w;
    }
}
