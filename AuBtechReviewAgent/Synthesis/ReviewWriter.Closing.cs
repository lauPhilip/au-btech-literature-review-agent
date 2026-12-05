// The closing call: the limitations of the evidence (PRISMA 2020 item 23b), the implications and the directions for future
// research (23d), the answers to the research questions and a short conclusion, written from the finished, checked results
// and discussion only. A question no evidence bears on is answered in code (#124); when the discussion call already
// answered the questions (#446) they are given as checked text and none are asked for. The certainty of the answers holds
// the conclusion's claims (#676, #847). A sentence that only says what the review read is dropped in code before the checks
// (#802), and one left pointing back to it is sent back once (#947). The soft checks share one budget and are sent back,
// then kept with a note: a conclusion that restates a printed answer (#937), is not prose (#968), repeats a result figure
// (#452), or claims more than its certainty; a thin future-research point (#850); a citation used as a subject (#950); one
// source's result stated as true of the field (#962); and, last, too many references in a sentence (#742), split in code.
// On the last try uncited findings are dropped in code, and a part that still fails costs only that part (#1008). With no
// acceptable answer the paper goes without these sections rather than with unchecked ones. The prompt is built in
// ReviewWriter.ClosingPrompt.cs, the salvage in ReviewWriter.ClosingSalvage.cs; the hard checks follow below.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

public static partial class ReviewWriter
{
    public const string FigureRule =
        "A figure from the results (a number, percentage or effect size) is given in its theme and at most once after it: the future research and the conclusion use none, and no part repeats a figure the answers, the discussion or another part already gives.";

    public const int MaxConclusionWords = 180;

    public static async Task<ClosingSections?> WriteClosingAsync(IChatCompletionService chat, WritingProfile profile, string topic, string goal,
        string facts, IReadOnlyList<SynthesisSection> sections, string discussion, ReviewEvidence evidence, int referenceCount, Action<string>? warn = null,
        IReadOnlyList<string>? researchQuestions = null, IReadOnlyCollection<string>? unanswered = null, IReadOnlyList<string>? givenAnswers = null,
        IReadOnlyList<AnswerCertainty>? certainty = null)
    {
        string results = string.Join("\n\n", sections.Select(x => $"### {x.Heading}\n{x.Text}"))
            + (string.IsNullOrWhiteSpace(discussion) ? "" : $"\n\n### Discussion\n{discussion}");
        var all = (researchQuestions ?? Array.Empty<string>()).Select((q, i) => (Id: QuestionId(i, profile), Text: q)).ToList();
        var given = all.Count > 0 && givenAnswers?.Count == all.Count ? givenAnswers : null;
        bool prose = profile.ConclusionAnswersQuestions;
        bool InCode((string Id, string Text) q) => given != null || unanswered?.Contains(q.Id) == true;
        var questions = all.Where(q => !InCode(q)).ToList();
        string checkedText = given == null ? results : results + "\n\n### Answers to the research questions\n" + AnswerLines(given, profile);
        string prompt = ClosingPrompt(profile, topic, goal, facts, results, evidence, all, questions, given, certainty);
        var strongVerb = SendBackOnce(t => StrongVerbProblem(t, LowestLevel(certainty), "the conclusion"));
        var thinPoints = FuturePointsOnce(profile);
        IReadOnlyList<string>? Printed(ClosingAnswer a) => prose ? null : questions.Count > 0 ? a.Answers : given;
        bool repeatSent = false;
        string? RepeatOnce(ClosingAnswer a)
        {
            if (repeatSent || RepeatedAnswerProblem(a.Conclusion, Printed(a)) is not { } problem) return null;
            repeatSent = true;
            return problem;
        }
        var dropped = new Dictionary<ClosingAnswer, List<string>>();
        var orphans = new Dictionary<ClosingAnswer, List<(string Dropped, string Next)>>();
        bool orphanSent = false;
        string? OrphanOnce(ClosingAnswer a)
        {
            if (orphanSent || orphans.GetValueOrDefault(a) is not [var first, ..]) return null;
            orphanSent = true;
            return $"the sentence \"{first.Dropped.Trim()}\" only says what this review read, so code leaves it out, and the next sentence, \"{first.Next.Trim()}\", then points back to nothing. Leave out what the review read, and open the next sentence with its subject named in full.";
        }
        string ownFacts = facts + "\n" + evidence.BaseFacts;
        string? Hard(ClosingAnswer a) => ClosingProblem(a.Limitations, a.Implications, a.FutureResearch, a.Conclusion, checkedText + "\n" + ownFacts, referenceCount,
            a.Answers, questions.Count, ownFacts: ownFacts, results: checkedText, evidence: evidence, profile: profile, givenAnswers: given, checkLoad: false, checkRepeat: false);
        ClosingAnswer? last = null;
        var uncited = new List<string>();
        TryValidator<ClosingAnswer> LastTryDrops(TryValidator<ClosingAnswer> inner) => (a, lastTry) =>
        {
            if (lastTry && last != a)
            {
                last = a;
                DropReadingBasisFrom(ComposeFuture(a), dropped, orphans);
                DropUncitedFromClosing(a, ownFacts, uncited);
            }
            return inner(a, lastTry);
        };
        try
        {
            ClosingAnswer answer;
            using (LlmStage.Begin("closing"))
                answer = await LlmJson.GetAsync<ClosingAnswer>(chat, prompt, LlmJson.JsonMode(0.3), LastTryDrops(WithSoftGuards<ClosingAnswer>(a => { DropReadingBasisFrom(ComposeFuture(a), dropped, orphans); return Hard(a); },
                    "closing call", warn, FigureSendBacks,
                    (a => OrphanOnce(a), "a sentence left pointing back to one dropped in code"),
                    (a => prose ? ConclusionShapeProblem(a.Conclusion, researchQuestions, $"{goal}\n{topic}\n{facts}\n{evidence.BaseFacts}\n{checkedText}\n{string.Join("\n", a.Answers ?? new())}\n{string.Join("\n", all.Select(q => q.Text))}") : null, "a conclusion that is not prose or says more than the results"),
                    (a => RepeatOnce(a), "a conclusion sentence that restates an answer"),
                    (a => ClosingFigureProblem(a, sections, discussion, given, facts + "\n" + evidence.BaseFacts), "a repeated result figure"),
                    (a => OverclaimProblem(a.Conclusion, certainty, "the conclusion"), "a claim stronger than the certainty of the evidence"),
                    (a => strongVerb(a.Conclusion), "a verb stronger than the certainty of the evidence"),
                    (a => thinPoints(a.FutureResearchPoints), "a future-research point without its population or outcome"),
                    (a => ClosingMarkerSubjectProblem(a, profile), "a citation used as a sentence's subject"),
                    (a => OneSourceAnswerProblem(a.Answers, evidence, profile) ?? OneSourceConclusionProblem(a.Conclusion, evidence, profile), "a result of one source stated as true of the field"),
                    (a => ClosingLoadProblem(a), LoadSendBack))), repairAttempts: 2);
            return Build(answer, ReferenceEquals(answer, last) ? uncited : new List<string>());
        }
        catch (Exception ex)
        {
            var salvage = new List<string>();
            if (ex is LlmOutputException && last != null && KeepPassingParts(last, Hard, salvage) is { } kept)
            {
                foreach (var note in salvage) warn?.Invoke(note);
                return Build(kept, uncited.Concat(dropped.GetValueOrDefault(last) ?? new()).ToList());
            }
            foreach (var note in salvage) warn?.Invoke(note);
            warn?.Invoke($"The limitations, implications, future research and conclusion could not be written: {ex.Message}");
            return null;
        }

        ClosingSections Build(ClosingAnswer answer, List<string> uncitedDrops)
        {
            if (StrongVerbProblem(answer.Conclusion, LowestLevel(certainty), "the conclusion") is { } stillStrong)
                warn?.Invoke($"The conclusion was kept although it still claims more than its certainty allows: {stillStrong}");
            if (FuturePointsProblem(answer.FutureResearchPoints, profile) is { } stillThin)
                warn?.Invoke($"The future research was kept although a point still lacks what EPICOT asks for: {stillThin}");
            var splits = DroppedRepeats(answer, Printed(answer));
            string Clean(string? text, string part) => SplitOverCited(MethodsSectionWriter.StripMarkdownEmphasis(text!.Trim()), part, splits);
            var modelAnswers = new Queue<string>((answer.Answers ?? new()).Where(a => !string.IsNullOrWhiteSpace(a)).Select((a, i) => Clean(a, $"answer {i + 1}")));
            var closing = new ClosingSections(Clean(answer.Limitations, "the limitations"), Clean(answer.Implications, "the implications"),
                Clean(answer.FutureResearch, "the future research"), Clean(answer.Conclusion, "the conclusion"),
                all.Count == 0 ? null : given?.ToList() ?? all.Select(q => InCode(q) ? UnansweredText(profile) : modelAnswers.Dequeue()).ToList(),
                profile.EpicotPoints ? Trimmed(answer.FutureResearchPoints) : null);
            foreach (var note in splits.Concat(dropped.GetValueOrDefault(answer) ?? new()).Concat(uncitedDrops)) warn?.Invoke(note);
            return closing;
        }
    }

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
