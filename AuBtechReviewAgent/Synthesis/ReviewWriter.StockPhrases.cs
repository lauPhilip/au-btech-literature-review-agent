// Stock phrases that mark text as written by a language model (issue #1017). The word lists come from the Wikipedia guide
// "Signs of AI writing" (CC BY-SA), sections "High density of 'AI vocabulary' words", "Superficial analyses" and "Negative
// parallelisms". The language edit (StylisticRefinerUtility) already bans some of these words for the abstract, rationale
// and objectives; the theme subsections and the discussion never pass through it, so this check covers them. The lists
// are short, whole words only, and leave out words a review uses in their plain sense ("key", "robust", "crucial");
// "underscore" counts only as a verb, not as the "_" character. A participle tacked on after a comma ("..., highlighting
// the importance of trust") and "not only ... but" are sent back too. Quoted text is a source's own words and is not
// judged. The check is soft: a text is sent back once, then kept with a note on file. The same lists are Vale rules in
// styles/TraceableAI/, which count what still gets through.
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

public static partial class ReviewWriter
{
    public const string StockPhraseRule =
        "Write plainly: never use \"delve\", \"underscore\", \"pivotal\", \"tapestry\", \"testament\", \"intricate\", \"showcase\" or \"evolving landscape\", " +
        "never end a sentence on a clause such as \", highlighting the importance of ...\", and never write \"not only ... but also ...\"; say what was found instead.";

    private static readonly Regex StockWord = new(
        @"\b(?:delv(?:e|es|ed|ing)|tapestr(?:y|ies)|testament|underscor(?:ed|ing)|underscores?\s+(?:the|that|how|its|their|a|an)|pivotal|" +
        @"intricac(?:y|ies)|intricate(?:ly)?|meticulous(?:ly)?|showcas(?:e|es|ed|ing)|groundbreaking|evolving\s+landscape)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, System.TimeSpan.FromSeconds(1));

    private static readonly Regex TackedOnMeaning = new(
        @",\s+(?:thereby\s+|thus\s+)?(?:highlighting|underscoring|emphasi[sz]ing|showcasing|symboli[sz]ing|fostering)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, System.TimeSpan.FromSeconds(1));

    private static readonly Regex NotOnlyBut = new(
        @"\bnot\s+(?:only|just|merely)\b[^.;:]{1,120}?\bbut\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, System.TimeSpan.FromSeconds(1));

    public static string? StockPhraseProblem(string? text, string part)
    {
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
        {
            string plain = WithoutQuotes(sentence);
            string quoted = $"{part}: \"{sentence.Trim()}\"";
            if (StockWord.Match(plain) is { Success: true } word)
                return $"{quoted} uses \"{word.Value}\", a word language models overuse. Say plainly what the sources found.";
            if (TackedOnMeaning.Match(plain) is { Success: true } tail)
                return $"{quoted} ends on a clause (\"{tail.Value.TrimStart(',', ' ')} ...\") that claims a meaning the sentence has not shown. Say who reports that meaning, or leave the clause out.";
            if (NotOnlyBut.IsMatch(plain))
                return $"{quoted} uses \"not only ... but\", a set-piece contrast. State both points directly.";
        }
        return null;
    }
}
