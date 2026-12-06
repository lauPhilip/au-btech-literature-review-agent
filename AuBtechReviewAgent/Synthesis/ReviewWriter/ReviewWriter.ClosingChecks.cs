// The hard checks on a closing answer (ClosingProblem, public for unit tests): every part is there, one answer per question,
// a conclusion of at most MaxConclusionWords words that takes no citations when there are research questions and does not
// restate an answer (#937, unless left to the soft check), at most three references in a sentence (#742, unless left to the
// soft check), no own count with a citation (#116), no uncited finding, though the limitations, the future research and the
// conclusion may name kinds of study (#561, run 289a0d3e), no sentence on what the review read (#802), no study left out of
// the themes cited outside the limitations (#166), and only reference numbers and figures the results or facts hold.
// DropReadingBasisFrom drops the sentences on what the review read from every part, once per answer, before these checks.
using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

public static partial class ReviewWriter
{
    private static string? DropReadingBasisFrom(ClosingAnswer a, Dictionary<ClosingAnswer, List<string>> dropped,
        Dictionary<ClosingAnswer, List<(string Dropped, string Next)>> orphans)
    {
        if (dropped.ContainsKey(a)) return a.Limitations;
        var notes = dropped[a] = new List<string>();
        var left = orphans[a] = new List<(string Dropped, string Next)>();
        a.Limitations = DropReadingBasis(a.Limitations, "the limitations", notes, left);
        a.Implications = DropReadingBasis(a.Implications, "the implications", notes, left);
        a.FutureResearch = DropReadingBasis(a.FutureResearch, "the future research", notes, left);
        a.Conclusion = DropReadingBasis(a.Conclusion, "the conclusion", notes, left);
        if (a.Answers != null) a.Answers = a.Answers.Select((t, i) => DropReadingBasis(t, $"answer {i + 1}", notes, left)).ToList();
        return a.Limitations;
    }

    public static string? ClosingProblem(string? limitations, string? implications, string? futureResearch, string? conclusion, string known, int referenceCount,
        IReadOnlyList<string>? answers = null, int questions = 0, string ownFacts = "", string results = "", ReviewEvidence? evidence = null, WritingProfile? profile = null,
        IReadOnlyList<string>? givenAnswers = null, bool checkLoad = true, bool checkRepeat = true)
    {
        if (questions > 0)
        {
            var given = (answers ?? new List<string>()).Where(a => !string.IsNullOrWhiteSpace(a)).ToList();
            if (given.Count != questions) return $"answers must hold exactly {questions} answer(s), one per research question; you gave {given.Count}.";
        }
        var parts = new List<(string Name, string? Text)>
        {
            ("limitations", limitations), ("implications", implications), ("futureResearch", futureResearch), ("conclusion", conclusion),
        };
        if (questions > 0) parts.AddRange(answers!.Select<string, (string Name, string? Text)>((a, i) => ($"answer {i + 1}", a)));
        var missing = parts.Where(p => string.IsNullOrWhiteSpace(p.Item2)).Select(p => p.Item1).ToList();
        if (missing.Count > 0) return $"{string.Join(", ", missing)} must not be empty.";
        if (conclusion!.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > MaxConclusionWords)
            return $"the conclusion is too long; keep it to three to five sentences of at most {MaxConclusionWords} words.";
        var printed = questions > 0 ? answers! : givenAnswers is { Count: > 0 } ? givenAnswers : null;
        if (checkRepeat && RepeatedAnswerProblem(conclusion, printed) is { } repeat) return repeat;
        if (printed != null && ThematicSynthesis.CitedIn(conclusion).Count > 0)
            return "the conclusion takes no citations when there are research questions: the answers carry them, and the conclusion is the review's own reading of the answers together.";
        foreach (var (name, text) in parts.Where(_ => checkLoad))
            if (CitationLoadProblem(text, part: name) is { } load) return load;
        foreach (var (name, text) in parts)
            if (OwnCountCited(text!, ownFacts, results) is { } own)
                return $"{name}: \"{own}\" states this review's own count and carries a citation; the review's own counts take no citation.";
        foreach (var (name, text) in parts)
            if (UncitedAttribution(text!, ownFacts.Length > 0 ? ownFacts : known, designsAllowed: name is "limitations" or "futureResearch" or "conclusion") is { } reported)
                return $"{name}: {reported}";
        foreach (var (name, text) in parts)
            if (ReadingBasisSentence(text!) is { } basis) return $"{name}: {ReadingBasisProblem(basis, profile ?? WritingProfile.Systematic)}";
        if (evidence != null)
            foreach (var (name, text) in parts.Where(p => p.Name != "limitations"))
                if (LeftOutCited(text!, evidence) is { } used) return $"{name}: {used} Name them only in the limitations.";
        var outside = parts.SelectMany(p => ThematicSynthesis.CitedIn(p.Item2!)).Where(r => r < 1 || r > referenceCount).Distinct().ToList();
        if (outside.Count > 0) return $"citation numbers {string.Join(", ", outside)} are not in the reference list.";
        var knownNumbers = NumbersIn(known);
        var unknown = parts.SelectMany(p => NumbersIn(p.Item2!)).Where(n => !knownNumbers.Contains(n)).Distinct().ToList();
        return unknown.Count > 0 ? $"the text uses {string.Join(", ", unknown)}, which is in neither the results nor the facts; use only their numbers." : null;
    }
}
