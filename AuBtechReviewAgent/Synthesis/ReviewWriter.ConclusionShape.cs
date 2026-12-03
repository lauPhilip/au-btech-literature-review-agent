using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

/// <summary>
/// The conclusion as a journal writes it (issue #968): one or two paragraphs of flowing prose that answer the research
/// questions in turn, without the questions as headings, labels or a list, and that state only what the results and the
/// discussion found. In run b0ead76c the conclusion was a list of bold questions with their answers, and its closing
/// paragraph added "a potential pattern of embedding fault tolerance directly within operational decision loops", which
/// no part before it says. The checks are soft: the closing is sent back for them, then kept with a note on file.
/// </summary>
public static partial class ReviewWriter
{
    /// <summary>The prompt rule on the conclusion when <see cref="WritingProfile.ConclusionAnswersQuestions"/> is on.</summary>
    public static string ConclusionProseRule(bool questions) =>
        $"\"conclusion\": one or two paragraphs of flowing prose, at most {MaxConclusionWords} words, that answer the review objective" +
        (questions ? " by answering the research questions in turn, in their order," : "") +
        " and state only what the results and the discussion found. " +
        (questions ? "Never repeat a research question, never label an answer with its id (such as \"RQ1\"), and write" : "Write") + " no heading, list or bold text. " +
        "Name how certain an answer is in words where it matters (\"on the evidence of a single simulation study\"). " +
        "Add nothing the results and the discussion do not already say: no new claim, interpretation, recommendation or direction, and no limitation, since those have their own parts.";

    // A question's id or number used as a label: "RQ1", "RQ1.1", "Research question 2", "Q2:".
    private static readonly Regex QuestionLabel = new(@"\bRQ\s*\d|\bresearch\s+question\s*\d|\bQ\d+\s*[:.)]", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // A line that opens as a list item or a heading: "- ", "* ", "1. ", "2) ", "# ", "**".
    private static readonly Regex ListOrHeading = new(@"^\s*(?:[-*•]\s|\d+[.)]\s|#+\s|\*\*|__)", RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly Regex ContentWord = new(@"\p{L}[\p{L}-]{4,}", RegexOptions.Compiled);

    // Words a conclusion uses to say how sure and how general its answer is; none of them is a claim of its own.
    private static readonly HashSet<string> ConclusionWords = new(StringComparer.Ordinal)
    {
        "about", "above", "across", "again", "along", "among", "answe", "avail", "based", "being", "certa", "concl", "curre", "direc", "evide",
        "first", "findi", "gener", "given", "indic", "limit", "moder", "other", "overa", "point", "quest", "rathe", "remai", "resea", "rests",
        "revie", "secon", "singl", "small", "sourc", "studi", "study", "sugge", "taken", "their", "there", "these", "third", "those", "toget",
        "under", "where", "which", "while", "whose", "withi", "would",
    };

    /// <summary>The content words of a text, each cut to its first five letters, so "evaluation" and "evaluated" meet.</summary>
    private static HashSet<string> ContentStems(string text) =>
        ContentWord.Matches(text ?? "").Select(m => m.Value.ToLowerInvariant()).Select(w => w.Length > 5 ? w[..5] : w).ToHashSet();

    /// <summary>A conclusion sentence brings in something new when this many of its content words are in no part before it.</summary>
    public const int NewWordsInConclusion = 3;

    /// <summary>
    /// Why the conclusion is not one or two paragraphs of prose that state only what <paramref name="known"/> (the results,
    /// the discussion, the answers and the questions) says, or null (issue #968): a question's id as a label, a question
    /// repeated, a list or a heading, more than two paragraphs, a citation <paramref name="known"/> does not have, or a
    /// sentence with <see cref="NewWordsInConclusion"/> or more content words that no part before it uses. Public for unit tests.
    /// </summary>
    public static string? ConclusionShapeProblem(string? conclusion, IReadOnlyList<string>? questions, string known)
    {
        string text = conclusion?.Trim() ?? "";
        if (text.Length == 0) return null;
        const string prose = "Write the conclusion as one or two paragraphs of flowing prose that answer the questions in turn, in their order, without repeating them.";
        if (QuestionLabel.Match(text) is { Success: true } label)
            return $"the conclusion labels an answer with \"{label.Value.Trim()}\". {prose}";
        if (ListOrHeading.Match(text) is { Success: true } item)
            return $"the conclusion has a list item or a heading (a line that opens with \"{item.Value.Trim()}\"). {prose}";
        if (CitationSupportChecker.SplitSentences(text).FirstOrDefault(s => s.TrimEnd().EndsWith('?')) is { } asked)
            return $"the conclusion asks \"{asked.Trim()}\"; it answers the questions and repeats none of them. {prose}";
        foreach (var q in questions ?? Array.Empty<string>())
        {
            string question = q.Trim().TrimEnd('?', '.').Trim();
            if (question.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 4 && text.Contains(question, StringComparison.OrdinalIgnoreCase))
                return $"the conclusion repeats the research question \"{question}\". {prose}";
        }
        int paragraphs = Regex.Split(text, @"\n\s*\n").Count(p => p.Trim().Length > 0);
        if (paragraphs > 2) return $"the conclusion has {paragraphs} paragraphs; write one or two.";
        var cited = ThematicSynthesis.CitedIn(known).ToHashSet();
        var added = ThematicSynthesis.CitedIn(text).Where(r => !cited.Contains(r)).Distinct().ToList();
        if (added.Count > 0)
            return $"the conclusion cites [{string.Join(", ", added)}], which the results and the discussion do not cite; it states only what they found.";
        var before = ContentStems(known);
        foreach (var sentence in CitationSupportChecker.SplitSentences(text))
        {
            var words = ContentWord.Matches(sentence).Select(m => m.Value)
                .Where(w => ContentStems(w).All(stem => !before.Contains(stem) && !ConclusionWords.Contains(stem)))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (words.Count >= NewWordsInConclusion)
                return $"the conclusion sentence \"{sentence.Trim()}\" uses words that no part before it uses ({string.Join(", ", words)}), so it says something the results and the discussion do not. State only what they found, in their terms; a limitation or a direction has its own part.";
        }
        return null;
    }
}
