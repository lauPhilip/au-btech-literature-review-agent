using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The conclusion as a journal writes it (issue #968), when WritingProfile.ConclusionAnswersQuestions is on: one or two
// paragraphs of flowing prose that answer the research questions in turn, without the questions as headings, labels or
// a list, and that state only what the results and the discussion found. In run b0ead76c the conclusion was a list of
// bold questions with their answers, and its closing paragraph added "a potential pattern of embedding fault tolerance
// directly within operational decision loops", which no part before it says. A question's id or number used as a label
// ("RQ1", "RQ1.1", "Research question 2", "Q2:"), a question repeated, a line that opens as a list item or a heading,
// more than two paragraphs, a citation the parts before it do not have, or a sentence with NewWordsInConclusion or more
// content words that no part before it uses is sent back. Content words are compared on their first five letters, so
// "evaluation" and "evaluated" meet, and words a conclusion uses to say how sure and how general its answer is are no
// claim of their own. A sentence may not end on a bare passive with no agent or complement ("these mechanisms are
// suggested"), and, with research questions, may not name a certainty level, which code writes as its own sentence
// after the conclusion (issue #987). With research questions, the conclusion stands in for the printed answers, so it
// answers every question: with two or more questions, at least one of each question's own words (first five letters,
// leaving out those every question shares and the words of a conclusion) appears in it (issue #1201: run 71a8ec8c's
// conclusion answered RQ1 and left out RQ2 and RQ3). A single question is answered by the conclusion as a whole, often
// in other words, so it is not checked. The self-check uses the same reading (UnansweredQuestions). A question's words
// can reach the conclusion through the topic alone: in run 6e0e730a "models" in "large language models" stood for RQ4
// ("Which models and configurations ... give the most accurate results"), and the conclusion gave no answer to it while
// the certainty sentence after it still rated "the fourth" (issue #1512). So where the answers are known, each cited
// answer's own words (first five letters, leaving out citations, those any other answer uses, those of the objective and
// topic, and the words of a conclusion) must meet the conclusion too. With research questions the conclusion is printed as one paragraph, the
// certainty sentences after it (OneParagraph). The checks are soft: the closing is sent back for them, then kept with a
// note on file.
public static partial class ReviewWriter
{
    public static string ConclusionProseRule(bool questions) =>
        $"\"conclusion\": one or two paragraphs of flowing prose, at most {MaxConclusionWords} words, that answer the review objective" +
        (questions ? " by answering the research questions in turn, in their order, every one of them," : "") +
        " and state only what the results and the discussion found. " +
        (questions ? "Never repeat a research question, never label an answer with its id (such as \"RQ1\"), and write" : "Write") + " no heading, list or bold text. " +
        (questions ? "Do not say how certain the evidence is or hedge an answer with its rating: code adds the certainty of the answers after the conclusion, as its own sentence. "
            : "Name how certain an answer is in words where it matters (\"on the evidence of a single simulation study\"). ") +
        "End every sentence on what it claims, never on a bare passive such as \"are suggested\" or \"is indicated\". " +
        "Add nothing the results and the discussion do not already say: no new claim, interpretation, recommendation or direction, and no limitation, since those have their own parts.";

    private static readonly Regex QuestionLabel = new(@"\bRQ\s*\d|\bresearch\s+question\s*\d|\bQ\d+\s*[:.)]", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ListOrHeading = new(@"^\s*(?:[-*•]\s|\d+[.)]\s|#+\s|\*\*|__)", RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly Regex ContentWord = new(@"\p{L}[\p{L}-]{4,}", RegexOptions.Compiled);

    private static readonly HashSet<string> ConclusionWords = new(StringComparer.Ordinal)
    {
        "about", "above", "across", "again", "along", "among", "answe", "avail", "based", "being", "certa", "concl", "curre", "direc", "evide",
        "first", "findi", "gener", "given", "indic", "limit", "moder", "other", "overa", "point", "quest", "rathe", "remai", "resea", "rests",
        "revie", "secon", "singl", "small", "sourc", "studi", "study", "sugge", "taken", "their", "there", "these", "third", "those", "toget",
        "under", "where", "which", "while", "whose", "withi", "would",
    };

    private static HashSet<string> ContentStems(string text) =>
        ContentWord.Matches(text ?? "").Select(m => m.Value.ToLowerInvariant()).Select(w => w.Length > 5 ? w[..5] : w).ToHashSet();

    private static readonly Regex BarePassiveEnd = new(
        @"\b(?:is|are|was|were|be|been|being)\s+(?:\w+ly\s+)?(?:suggested|indicated|implied|proposed|recommended|highlighted|supported|shown|demonstrated|evidenced|noted)\W*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex CertaintyNamed = new(@"\b(?:high|moderate|low|very\s+low)\s+certainty\b|\brated\s+(?:high|moderate|low|very\s+low)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public static string? ConclusionWordingProblem(string? conclusion, bool questions)
    {
        foreach (var sentence in CitationSupportChecker.SplitSentences(conclusion ?? "").Select(s => s.Trim()))
        {
            if (BarePassiveEnd.Match(sentence) is { Success: true } passive)
                return $"the conclusion sentence \"{sentence}\" ends on \"{passive.Value.Trim().TrimEnd('.', '!', ';', ':')}\", which says nothing: say what is suggested or what it suggests, and end the sentence on that.";
            if (questions && CertaintyNamed.Match(sentence) is { Success: true } named)
                return $"the conclusion sentence \"{sentence}\" names the certainty (\"{named.Value}\"). Code adds the certainty of the answers after the conclusion as its own sentence, so leave it out and state the answers.";
        }
        return null;
    }

    public const int NewWordsInConclusion = 3;

    public static string? ConclusionShapeProblem(string? conclusion, IReadOnlyList<string>? questions, string known, IReadOnlyList<string>? answers = null, string? frame = null)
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
        if (UnansweredQuestions(text, questions, answers, frame) is [var missed, ..])
            return $"the conclusion does not answer research question {missed + 1} (\"{questions![missed].Trim()}\"): none of its own terms appears. {prose} " +
                   "Where a figure is already given elsewhere, state the answer without the figure rather than leave the answer out.";
        return ConclusionWordingProblem(text, questions is { Count: > 0 });
    }

    private static readonly HashSet<string> QuestionWords = new(StringComparer.Ordinal) { "repor", "descr", "ident", "discu", "liter" };

    private static readonly Regex CitationMark = new(@"\[[^\]\n]*\]|\\cite\w*\{[^}]*\}", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public static string OneParagraph(string conclusion) =>
        string.Join(" ", Regex.Split(conclusion.Trim(), @"\s*\n\s*\n\s*").Where(p => p.Length > 0));

    public static List<int> UnansweredQuestions(string? conclusion, IReadOnlyList<string>? questions, IReadOnlyList<string>? answers = null, string? frame = null)
    {
        var missed = new List<int>();
        if (questions is not { Count: > 1 } || string.IsNullOrWhiteSpace(conclusion)) return missed;
        var stems = questions.Select(q => ContentStems(q).Where(s => !ConclusionWords.Contains(s) && !QuestionWords.Contains(s)).ToHashSet()).ToList();
        var shared = questions.Count > 1 ? stems.Skip(1).Aggregate(new HashSet<string>(stems[0]), (all, next) => { all.IntersectWith(next); return all; }) : new HashSet<string>();
        var said = ContentStems(conclusion);
        for (int i = 0; i < stems.Count; i++)
        {
            var own = stems[i].Where(s => !shared.Contains(s)).ToList();
            if (own.Count > 0 && !own.Any(said.Contains)) missed.Add(i);
        }
        if (answers?.Count != questions.Count) return missed;
        var framed = ContentStems(frame ?? "");
        var answerStems = answers.Select(a => ThematicSynthesis.CitedIn(a ?? "").Count == 0 ? new HashSet<string>()
            : ContentStems(CitationMark.Replace(a!, " ")).Where(s => !ConclusionWords.Contains(s) && !QuestionWords.Contains(s) && !framed.Contains(s)).ToHashSet()).ToList();
        for (int i = 0; i < answerStems.Count; i++)
        {
            var own = answerStems[i].Where(s => !answerStems.Where((_, j) => j != i).Any(other => other.Contains(s))).ToList();
            if (own.Count > 0 && !own.Any(said.Contains) && !missed.Contains(i)) missed.Add(i);
        }
        missed.Sort();
        return missed;
    }
}
