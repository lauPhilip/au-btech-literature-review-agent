using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The code checks of plain technical English (based on ASD-STE100, at about 80 per cent; issue #599). They are simple
// and deterministic on purpose: sentences are split after ., ! or ? when the next sentence starts, but not after a
// common abbreviation or an initial, with citations kept whole; words are counted without citation markers, and a
// number such as 1,234 or 3.5 is one word. A sentence over MaxSentenceWords words is a fault the language edit must
// split; TargetSentenceWords is the target length of a descriptive sentence. A noun cluster of more than MaxNounCluster
// words or a paragraph of more than MaxParagraphSentences sentences is only flagged, as a sentence for the ledger, and
// a flag never fails an edit. PlainEnglishMeasures is what the edit measured in one text: the number of sentences, the
// mean and longest sentence length in words, and the shares (0 to 1) of sentences over the 25-word target and with a
// passive verb.
//
// The passive and noun-cluster tests are heuristics, for measurement only. A passive is a form of "to be", an optional
// adverb or "not", then a past participle, regular (-ed) or a common irregular one ("records were screened"). A noun
// cluster is a run of noun-like words ("software defect prediction model accuracy"): quotations, citation markers and
// brackets are left out, a word with a capital letter or a digit (a name such as GPT-4 or PRISMA, or a number) ends a
// run, and so does a plural noun, as in English, so names, numbers, quotes and citations are never flagged. Common
// verbs of academic prose that would otherwise read as nouns do not join a run.
public sealed record PlainEnglishMeasures(int Sentences, double MeanSentenceWords, double ShareOver25Words, double SharePassive, int LongestSentenceWords);

public static class PlainEnglish
{
    public const int TargetSentenceWords = 25;

    public const int MaxSentenceWords = 30;

    public const int MaxParagraphSentences = 6;

    public const int MaxNounCluster = 3;

    private static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "e.g.", "i.e.", "al.", "etc.", "cf.", "vs.", "approx.", "fig.", "figs.", "eq.", "no.", "nos.", "dr.", "prof.", "ca.", "resp.", "viz.",
        "ref.", "refs.", "vol.", "pp.", "p.", "ch.", "sec.", "mr.", "ms.", "st.",
    };

    private static readonly Regex Boundary = new(@"(?<=[.!?][""”’)]?)\s+(?=[\p{Lu}\[(""“‘\d])", RegexOptions.Compiled);
    private static readonly Regex Marker = new(@"\[[^\]]*\]", RegexOptions.Compiled);
    private static readonly Regex WordToken = new(@"[\p{L}\p{N}]+(?:['’.,/\-][\p{L}\p{N}]+)*", RegexOptions.Compiled);

    private static readonly Regex Passive = new(
        @"\b(?:am|is|are|was|were|be|been|being)\s+(?:(?:not|\w+ly)\s+)?(?:(?!(?:need|indeed|seed|speed|feed|proceed|exceed|succeed|embed|hundred|shed|red|bed)\b)\w{2,}ed|" +
        @"done|found|given|known|made|seen|shown|taken|written|chosen|drawn|kept|held|set|put|read|run|built|led|met|sent|told|thought|brought|" +
        @"left|lost|meant|understood|begun|broken|driven|grown|hidden|spoken|thrown|cut|split|spread|paid|said|sought|won|worn|undertaken|withdrawn)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static List<string> Sentences(string? text)
    {
        var sentences = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return sentences;
        foreach (var piece in Boundary.Split(text.Trim()).Select(p => p.Trim()).Where(p => p.Length > 0))
        {
            if (sentences.Count > 0 && EndsWithAbbreviation(sentences[^1])) sentences[^1] += " " + piece;
            else sentences.Add(piece);
        }
        return sentences;
    }

    private static bool EndsWithAbbreviation(string sentence)
    {
        string last = sentence[(sentence.LastIndexOfAny(new[] { ' ', '(', '\n' }) + 1)..];
        return Abbreviations.Contains(last) || Regex.IsMatch(last, @"^\p{Lu}\.$");
    }

    public static List<string> Paragraphs(string? text) =>
        string.IsNullOrWhiteSpace(text) ? new List<string>()
            : Regex.Split(text.Trim(), @"\n\s*\n").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();

    public static int Words(string sentence) => WordToken.Matches(Marker.Replace(sentence ?? "", " ")).Count;

    public static bool IsPassive(string sentence) => Passive.IsMatch(Marker.Replace(sentence ?? "", " "));

    public static List<(string Sentence, int Words)> LongSentences(string? text) =>
        Paragraphs(text).SelectMany(Sentences).Select(s => (s, Words(s))).Where(x => x.Item2 > MaxSentenceWords).ToList();

    public static PlainEnglishMeasures? Measure(string? text)
    {
        var sentences = Paragraphs(text).SelectMany(Sentences).Where(s => Words(s) > 0).ToList();
        if (sentences.Count == 0) return null;
        var words = sentences.Select(Words).ToList();
        return new PlainEnglishMeasures(sentences.Count, Math.Round(words.Average(), 1),
            Math.Round(words.Count(w => w > TargetSentenceWords) / (double)sentences.Count, 2),
            Math.Round(sentences.Count(IsPassive) / (double)sentences.Count, 2), words.Max());
    }

    public static List<string> Flags(string? text)
    {
        var flags = new List<string>();
        foreach (var (paragraph, i) in Paragraphs(text).Select((p, i) => (p, i + 1)))
        {
            var sentences = Sentences(paragraph);
            if (sentences.Count > MaxParagraphSentences)
                flags.Add($"Paragraph {i} has {sentences.Count} sentences (more than {MaxParagraphSentences}).");
            foreach (var cluster in sentences.SelectMany(NounClusters))
                flags.Add($"Noun cluster of {cluster.Split(' ').Length} words: \"{cluster}\".");
        }
        return flags;
    }

    public static List<string> NounClusters(string sentence)
    {
        string text = Regex.Replace(sentence ?? "", @"""[^""]*""|“[^”]*”|‘[^’]*’|\[[^\]]*\]|\([^)]*\)", " ; ");
        var clusters = new List<string>();
        var run = new List<string>();
        void Close()
        {
            if (run.Count > MaxNounCluster) clusters.Add(string.Join(" ", run));
            run.Clear();
        }
        bool first = true;
        foreach (Match token in Regex.Matches(text, @"[\p{L}\p{N}][\p{L}\p{N}'’\-]*|[^\s\p{L}\p{N}]"))
        {
            string word = token.Value;
            if (first && word.Length > 1 && char.IsUpper(word[0]) && word[1..].All(c => !char.IsUpper(c))) word = char.ToLowerInvariant(word[0]) + word[1..];
            first = false;
            if (!NounLike(word)) { Close(); continue; }
            run.Add(word);
            if (IsPlural(word)) Close();
        }
        Close();
        return clusters;
    }

    private static bool NounLike(string word) =>
        word.Length >= 2 && word.All(c => char.IsLower(c) || c == '-') && !FunctionWords.Contains(word) && !Verbs.Contains(word)
        && !word.EndsWith("ly", StringComparison.Ordinal) && !(word.Length > 4 && word.EndsWith("ed", StringComparison.Ordinal));

    private static bool IsPlural(string word) =>
        word.Length > 3 && word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal) && !word.EndsWith("us", StringComparison.Ordinal) && !word.EndsWith("is", StringComparison.Ordinal);

    private static readonly HashSet<string> FunctionWords = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "this", "that", "these", "those", "and", "or", "but", "nor", "of", "in", "on", "at", "by", "for", "with", "from", "to",
        "into", "onto", "over", "under", "about", "as", "than", "then", "so", "such", "not", "no", "all", "any", "each", "every", "both", "either",
        "neither", "some", "many", "much", "more", "most", "less", "few", "other", "own", "same", "is", "are", "was", "were", "be", "been", "being",
        "am", "has", "have", "had", "do", "does", "did", "can", "could", "may", "might", "must", "shall", "should", "will", "would", "it", "its",
        "they", "them", "their", "we", "our", "us", "he", "she", "his", "her", "you", "your", "which", "who", "whom", "whose", "what", "when",
        "where", "why", "how", "while", "if", "because", "although", "though", "whereas", "also", "only", "very", "well", "yet", "still", "even",
        "just", "there", "here", "up", "out", "off", "between", "among", "across", "through", "during", "before", "after", "since", "until",
        "against", "within", "without", "per", "via", "versus", "whether", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine",
        "ten", "first", "second", "third", "often", "rarely", "never", "always", "however", "thus", "therefore", "hence", "instead", "rather",
    };

    private static readonly HashSet<string> Verbs = new(StringComparer.Ordinal)
    {
        "report", "reports", "show", "shows", "suggest", "suggests", "find", "finds", "use", "uses", "need", "needs", "include", "includes",
        "describe", "describes", "propose", "proposes", "provide", "provides", "support", "supports", "remain", "remains", "make", "makes",
        "help", "helps", "require", "requires", "increase", "increases", "reduce", "reduces", "improve", "improves", "keep", "keeps", "lead",
        "leads", "allow", "allows", "enable", "enables", "affect", "affects", "depend", "depends", "differ", "differs", "address", "addresses",
        "examine", "examines", "indicate", "indicates", "identify", "identifies", "apply", "applies", "offer", "offers", "rely", "relies",
        "tend", "tends", "seem", "seems", "appear", "appears", "become", "becomes", "give", "gives", "take", "takes", "know", "knows",
        "mean", "means", "get", "gets", "vary", "varies", "compare", "compares", "measure", "measures", "map", "maps", "lack", "lacks",
    };
}
