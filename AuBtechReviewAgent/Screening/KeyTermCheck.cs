using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Whether a screener's quote for a part of the inclusion criterion names the part, or only a stand-in for it (#1189).
// In the benchmark reruns on 19c6f4e the screener included studies whose quotes showed "matching networks", "Pareto
// solutions" or molecules for a criterion that asked for algorithms, and a graph neural network for a knowledge graph.
// The prompt defines the key terms; this check is the part code can do. It reads the part's words without the words
// that only frame a criterion (Generic: articles, "describe", "evaluate", "outcome", "study" and the like) and asks
// that the quote hold one of them, compared on their first five letters so "algorithms" and "algorithm" or "evaluate"
// and "evaluation" match, or an abbreviation of two to four words in a row, so "LLMs" stands for "large language
// models" and "KG" for "knowledge graph". A part about outcomes, such as "measure or evaluate the outcome" or "report
// experimental results", is shown by a figure or a word of evaluation rather than by its own words (OutcomeEvidenceCheck,
// #1297); any other part of framing words only needs nothing. A part that opens on a case study, setting, context,
// domain or sector ("with a case study on industrial machinery", "in a real-world setting") is shown by an instance of
// that setting, so its found quote need not repeat its words (#1506: the Razaq run 3d91b732 turned 64 yes answers such
// as "application in aviation assembly" and "bearing fault diagnosis" into unclear). A part that names a subject first
// ("apply a knowledge graph in a manufacturing setting") keeps the word check. It cannot tell a graph neural network from a knowledge graph, since both say "graph"; the prompt does.
public static partial class KeyTermCheck
{
    public static bool Names(string? quote, string? part)
    {
        var partWords = Words(part);
        if (OutcomeEvidenceCheck.IsOutcomePart(partWords, Generic)) return OutcomeEvidenceCheck.Shows(quote);
        if (IsSettingPart(partWords)) return true;
        var terms = partWords.Where(w => !Generic.Contains(w)).ToList();
        if (terms.Count == 0) return true;
        var quoteWords = Words(quote);
        if (terms.Any(t => quoteWords.Any(q => SameWord(t, q)))) return true;
        var quoteAbbreviations = Abbreviations(quoteWords);
        var partAbbreviations = Abbreviations(partWords);
        return terms.Any(t => quoteAbbreviations.Contains(Singular(t)))
            || quoteWords.Where(q => !Generic.Contains(q)).Any(q => partAbbreviations.Contains(Singular(q)));
    }

    public static bool IsSettingPart(IReadOnlyList<string> partWords) =>
        partWords.SkipWhile(SettingOpeners.Contains).FirstOrDefault() is { } first && SettingWords.Contains(first);

    private static readonly HashSet<string> SettingOpeners = new(StringComparer.Ordinal)
    {
        "with", "in", "on", "within", "through", "via", "from", "include", "includes", "including", "and", "a", "an", "the", "at", "least",
        "one", "real", "world", "practical", "field", "applied",
    };

    private static readonly HashSet<string> SettingWords = new(StringComparer.Ordinal)
    {
        "case", "cases", "setting", "settings", "context", "contexts", "domain", "domains", "sector", "sectors",
    };

    public static bool AsksForOutcomes(string? part) => OutcomeEvidenceCheck.IsOutcomePart(Words(part), Generic);

    private static bool SameWord(string a, string b) =>
        a == b || (a.Length >= 5 && b.Length >= 5 && string.CompareOrdinal(a, 0, b, 0, 5) == 0);

    private static string Singular(string word) => word.Length > 2 && word.EndsWith('s') ? word[..^1] : word;

    private static HashSet<string> Abbreviations(List<string> words)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        for (int start = 0; start < words.Count; start++)
            for (int length = 2; length <= 4 && start + length <= words.Count; length++)
                found.Add(string.Concat(words.Skip(start).Take(length).Select(w => w[0])));
        return found;
    }

    private static List<string> Words(string? text) =>
        WordPattern().Matches((text ?? "").ToLowerInvariant()).Select(m => m.Value).ToList();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordPattern();

    private static readonly HashSet<string> Generic = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "of", "in", "on", "for", "to", "and", "or", "with", "without", "that", "which", "who", "whose", "by", "from",
        "as", "at", "into", "onto", "about", "between", "within", "its", "their", "this", "these", "those", "such", "any", "some",
        "all", "each", "every", "other", "more", "most", "is", "are", "be", "been", "being", "was", "were", "has", "have", "had",
        "can", "may", "must", "should", "will", "would", "than", "not", "no", "only", "also", "both", "either", "whether", "how",
        "what", "when", "where", "why", "they", "them", "it", "e", "g", "eg", "etc",
        "use", "uses", "used", "using", "apply", "applies", "applied", "applying", "describe", "describes", "described", "describing",
        "evaluate", "evaluates", "evaluated", "evaluating", "evaluation", "evaluations", "measure", "measures", "measured", "measuring",
        "measurement", "measurements", "outcome", "outcomes", "result", "results", "report", "reports", "reported", "reporting",
        "present", "presents", "presented", "presenting", "propose", "proposes", "proposed", "proposing", "develop", "develops",
        "developed", "developing", "development", "design", "designs", "designed", "designing", "generate", "generates", "generated",
        "generating", "create", "creates", "created", "creating", "produce", "produces", "produced", "producing", "build", "builds",
        "built", "building", "introduce", "introduces", "introduced", "provide", "provides", "provided", "investigate", "investigates",
        "investigated", "examine", "examines", "examined", "analyse", "analyses", "analyze", "analyzes", "analysed", "analyzed",
        "analysis", "assess", "assesses", "assessed", "assessing", "assessment", "compare", "compares", "compared", "comparing",
        "comparison", "improve", "improves", "improved", "address", "addresses", "addressed", "focus", "focuses", "focused", "study",
        "studies", "studied", "paper", "papers", "article", "articles", "work", "works", "research", "approach", "approaches",
        "method", "methods", "methodology", "new", "novel", "form", "forms", "kind", "kinds", "type", "types", "case", "cases",
        "documented", "empirical", "primary", "give", "gives", "given", "show", "shows", "shown",
    };
}
