// The closing call: the limitations of the evidence (PRISMA 2020 item 23b), the implications and the directions for future
// research (23d), the answers to the research questions and a short conclusion, written from the finished, checked results
// and discussion only. A question no evidence bears on is answered in code (#124); when the discussion call already
// answered the questions (#446) they are given as checked text and none are asked for. The certainty of the answers holds
// the conclusion's claims (#676, #847). A sentence that only says what the review read is dropped in code before the checks
// (#802), and one left pointing back to it is sent back once (#947). Limitations that name no limitation are sent back,
// and opened with a sentence written in code when they still name none (#1179, ReviewWriter.LimitationCheck.cs). The soft checks share one budget and are sent back,
// then kept with a note: a conclusion that restates a printed answer (#937), is not prose (#968), repeats a result figure
// (#452), or claims more than its certainty; a thin future-research point (#850); a citation used as a subject (#950); one
// source's result stated as true of the field (#962); in the model's own answers, a figure that names only a condition or a
// plural for one source, as in the discussion's answers (#1009); and, last, too many references in a sentence (#742), split in code.
// The model's own answers keep that rule outside the budget, as in the discussion: sent back on every try but the last, and
// not kept when still over it after the split, so the module falls back to its next source of answers (#1127).
// On the last try uncited findings are dropped in code, and a part that still fails costs only that part (#1008). With no
// acceptable answer the paper goes without these sections rather than with unchecked ones. The prompt is built in
// ReviewWriter.ClosingPrompt.cs, the hard checks are in ReviewWriter.ClosingChecks.cs, the salvage in ReviewWriter.ClosingSalvage.cs.
// The prompt lists the result figures the answers and the discussion already gave (PlacedFigures, issue #1128), and
// says to leave a figure out of a sentence rather than the sentence out, since run 71a8ec8c's conclusion dropped the
// answers to two of its three questions with their figures (issue #1201).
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
        string ownFacts = facts + "\n" + evidence.BaseFacts;
        string placed = PlacedFigures.Of(ownFacts, (given ?? Array.Empty<string>()).Select((t, i) => ($"answer {i + 1}", t ?? "")).Append(("the discussion", discussion ?? "")))
            .Block("RESULT FIGURES ALREADY GIVEN AFTER THE RESULTS (give none of them again: leave the figure out of the sentence and keep the sentence, so every research question keeps its answer)", within: FigureKeys(string.Join("\n\n", sections.Select(x => x.Text)), ownFacts));
        string prompt = ClosingPrompt(profile, topic, goal, facts, results + placed, evidence, all, questions, given, certainty);
        var strongVerb = SendBackOnce(t => StrongVerbProblem(t, LowestLevel(certainty), "the conclusion"));
        var thinPoints = FuturePointsOnce(profile);
        var limitationless = SendBackOnce(t => LimitationlessProblem(t, profile));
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
        string? Hard(ClosingAnswer a) => ClosingProblem(a.Limitations, a.Implications, a.FutureResearch, a.Conclusion, checkedText + "\n" + ownFacts, referenceCount,
            a.Answers, questions.Count, ownFacts: ownFacts, results: checkedText, evidence: evidence, profile: profile, givenAnswers: given, checkLoad: false, checkRepeat: false);
        string? Checked(ClosingAnswer a) { DropReadingBasisFrom(ComposeFuture(a), dropped, orphans); return Hard(a); }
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
                answer = await LlmJson.GetAsync<ClosingAnswer>(chat, prompt, LlmJson.JsonMode(0.3), LastTryDrops(WithAnswerLoad(WithSoftGuards<ClosingAnswer>(Checked,
                    "closing call", warn, FigureSendBacks,
                    (a => OrphanOnce(a), "a sentence left pointing back to one dropped in code"),
                    (a => limitationless(a.Limitations), "limitations that name no limitation"),
                    (a => prose ? ConclusionShapeProblem(a.Conclusion, researchQuestions, $"{goal}\n{topic}\n{ownFacts}\n{checkedText}\n{string.Join("\n", a.Answers ?? new())}\n{string.Join("\n", all.Select(q => q.Text))}", given ?? (questions.Count == all.Count ? a.Answers : null), $"{goal}\n{topic}") : null, "a conclusion that is not prose or says more than the results"),
                    (a => RepeatOnce(a), "a conclusion sentence that restates an answer"),
                    (a => ClosingFigureProblem(a, sections, discussion, given, ownFacts), "a repeated result figure"),
                    (a => OverclaimProblem(a.Conclusion, certainty, "the conclusion"), "a claim stronger than the certainty of the evidence"),
                    (a => strongVerb(a.Conclusion), "a verb stronger than the certainty of the evidence"),
                    (a => CertaintyReasonProblem(a.Conclusion, "the conclusion") ?? CertaintyReasonProblem(a.Limitations, "the limitations"), "a reason of its own for a certainty rating"),
                    (a => thinPoints(a.FutureResearchPoints), "a future-research point without its population or outcome"),
                    (a => ClosingMarkerSubjectProblem(a, profile), "a citation used as a sentence's subject"),
                    (a => OneSourceAnswerProblem(a.Answers, evidence, profile) ?? OneSourceConclusionProblem(a.Conclusion, evidence, profile), "a result of one source stated as true of the field"),
                    (a => questions.Count == 0 ? null : AnswerFigureProblem(a.Answers, profile), "a figure without what it measures, or a plural for one source"),
                    (a => ClosingLoadProblem(a), LoadSendBack)), Checked, a => questions.Count > 0 ? a.Answers : null, "closing call", warn)), repairAttempts: 2);
            return Build(answer, ReferenceEquals(answer, last) ? uncited : new List<string>());
        }
        catch (Exception ex)
        {
            var salvage = new List<string>();
            var failed = new List<(string Name, string Problem)>();
            var kept = ex is LlmOutputException && last != null ? KeepPassingParts(last, Hard, salvage, failed) : null;
            if (kept != null && failed.Count > 0) kept = await RetryFailedPartsAsync(chat, prompt, kept, failed, Hard, ownFacts, salvage);
            foreach (var note in salvage) warn?.Invoke(note);
            if (kept != null) return Build(kept, uncited.Concat(dropped.GetValueOrDefault(last!) ?? new()).ToList());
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
            var written = (answer.Answers ?? new()).Where(a => !string.IsNullOrWhiteSpace(a)).Select((a, i) => Clean(a, $"answer {i + 1}")).ToList();
            bool kept = questions.Count == 0 || AnswersKept(written, "closing call", warn);
            var modelAnswers = new Queue<string>(written);
            var closing = new ClosingSections(WithCodeLimitation(Clean(answer.Limitations, "the limitations"), evidence, profile, warn), Clean(answer.Implications, "the implications"),
                Clean(answer.FutureResearch, "the future research"),
                prose && all.Count > 0 ? OneParagraph(Clean(answer.Conclusion, "the conclusion")) : Clean(answer.Conclusion, "the conclusion"),
                all.Count == 0 || !kept ? null : given?.ToList() ?? all.Select(q => InCode(q) ? UnansweredText(profile) : modelAnswers.Dequeue()).ToList(),
                profile.EpicotPoints ? Trimmed(answer.FutureResearchPoints) : null);
            foreach (var note in splits.Concat(dropped.GetValueOrDefault(answer) ?? new()).Concat(uncitedDrops)) warn?.Invoke(note);
            return closing;
        }
    }
}
