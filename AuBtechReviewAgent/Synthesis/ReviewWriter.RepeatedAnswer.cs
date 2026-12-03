using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

/// <summary>
/// The conclusion and the answers to the research questions (issue #117): the answers are printed just before the
/// conclusion, so a conclusion sentence that restates one is sent back once and, if it is still there after the last
/// try, dropped in code (issue #937).
/// </summary>
public static partial class ReviewWriter
{
    /// <summary>
    /// What the paper says in place of a conclusion whose every sentence restated an answer (issue #937): in run c65968f9
    /// one such sentence cost the paper its limitations, implications, future research and conclusion.
    /// </summary>
    public const string ConclusionRestatedText =
        "The conclusion was not written: every sentence of it restated an answer to a research question, and the answers above stand as the review's conclusion.";

    /// <summary>The message that sends back a conclusion sentence that restates a printed answer, or null. Public for unit tests.</summary>
    public static string? RepeatedAnswerProblem(string? conclusion, IReadOnlyList<string>? printed) =>
        printed is { Count: > 0 } && RepeatedAnswer(conclusion ?? "", printed) is { } repeat
            ? $"conclusion sentence {repeat.Sentence} restates the answer to RQ{repeat.Answer}; the answers are printed just before the conclusion, so say what they mean together for the review objective instead."
            : null;

    /// <summary>
    /// <paramref name="conclusion"/> without the sentences that restate a printed answer (issue #937), each written to
    /// <paramref name="notes"/>. The answers carry the citations, so nothing cited is lost; when no sentence is left,
    /// <see cref="ConclusionRestatedText"/> says so in the paper. Public for unit tests.
    /// </summary>
    public static string DropRepeatedAnswers(string? conclusion, IReadOnlyList<string>? printed, List<string> notes)
    {
        string text = conclusion ?? "";
        if (printed is not { Count: > 0 } || text.Trim().Length == 0) return text;
        while (RepeatedAnswer(text, printed) is { } repeat)
        {
            string sentence = CitationSupportChecker.SplitSentences(text)[repeat.Sentence - 1];
            string before = text;
            text = WithoutSentences(text, s => s == sentence, s =>
                notes.Add($"In the conclusion, a sentence that still restated the answer to RQ{repeat.Answer} after the last try was dropped in code, because the answers are printed just before the conclusion: \"{s.Trim()}\""),
                (_, next) => notes.Add(OrphanNote("the conclusion", next)));
            if (text == before) break;
        }
        if (text.Trim().Length > 0) return text;
        notes.Add("Every sentence of the conclusion restated an answer, so the paper says in its place that the conclusion was not written; the limitations, implications and future research were kept.");
        return ConclusionRestatedText;
    }

    /// <summary>Drops the restating sentences from a closing answer's conclusion and returns the notes on them.</summary>
    private static List<string> DroppedRepeats(ClosingAnswer answer, IReadOnlyList<string>? printed)
    {
        var notes = new List<string>();
        answer.Conclusion = DropRepeatedAnswers(answer.Conclusion, printed, notes);
        return notes;
    }

    /// <summary>Words too common to tell two sentences apart.</summary>
    private static readonly HashSet<string> CommonWords = new(StringComparer.Ordinal)
    {
        "that", "this", "with", "from", "their", "they", "them", "have", "were", "which", "also", "than", "these", "those",
        "into", "more", "most", "what", "when", "where", "does", "only", "some", "such", "both", "each", "other", "there",
        "while", "about", "through", "studies", "study", "review", "results", "evidence",
    };

    private static HashSet<string> ContentWords(string sentence) =>
        Regex.Matches(sentence.ToLowerInvariant(), @"\p{L}{4,}").Select(m => m.Value).Where(w => !CommonWords.Contains(w)).ToHashSet();

    /// <summary>
    /// The first conclusion sentence that restates an answer to a research question, by number, or null (issue #117).
    /// A sentence restates an answer when nearly all the content words of the shorter of the two are in the other.
    /// Public for unit tests.
    /// </summary>
    public static (int Sentence, int Answer)? RepeatedAnswer(string conclusion, IReadOnlyList<string> answers)
    {
        var answerSentences = answers
            .SelectMany((a, i) => CitationSupportChecker.SplitSentences(a ?? "").Select(s => (Answer: i + 1, Words: ContentWords(s))))
            .Where(a => a.Words.Count >= 4)
            .ToList();
        var sentences = CitationSupportChecker.SplitSentences(conclusion);
        for (int i = 0; i < sentences.Count; i++)
        {
            var words = ContentWords(sentences[i]);
            if (words.Count < 4) continue;
            foreach (var a in answerSentences)
            {
                int shared = words.Count(a.Words.Contains);
                if (shared >= 0.8 * Math.Min(words.Count, a.Words.Count)) return (i + 1, a.Answer);
            }
        }
        return null;
    }
}
