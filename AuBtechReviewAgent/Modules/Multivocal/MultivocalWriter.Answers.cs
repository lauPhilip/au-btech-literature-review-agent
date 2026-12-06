using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The answers to the research questions, the discussion that builds on them, and the parts after it (issues #460,
// #461): the shared answers-first path of the systematic review, with the questions numbered as the plan numbers them.
// The discussion with the answers first comes from one call (issue #446) and is tried again once when it fails its
// checks; a discussion that fails on every try is never left out unseen, but replaced by a text in code (issue #460).
// Every question gets an answer in the plan's order: the model's from the discussion call, or one written in code for a
// question that is counted, that no extracted source states anything about, whose findings formed no theme that could
// be written up, or whose discussion failed. The limitations of the evidence, the implications for practitioners, the
// directions for researchers and the conclusion are written after the discussion through the shared closing step, with
// the answers as given text.
public sealed partial class MultivocalWriter
{
    public const string DiscussionUnwrittenText =
        "The discussion could not be written: the language model's answer failed the checks in code on every try. " +
        "The answers to the research questions it writes, the limitations of the evidence, the implications and the conclusion are missing for the same reason. " +
        "The results above, the answers counted in code and the limitations of the review written in code stand as they are.";

    public const string AnswerUnwrittenText =
        "The answer to this question is written with the discussion, which could not be written; the theme sections on it are in the results.";

    public const string NoSourceText =
        "No extracted source states anything this question asks about, so the review cannot answer it from these sources.";

    public const string NoThemeText =
        "The sources' findings on this question formed no theme that could be written up, so the review does not answer it.";

    public const int DiscussionTries = 2;

    public static (List<string> Ids, List<string> Texts) Questions(MultivocalPlan plan)
    {
        var numbered = plan.Numbered();
        return (numbered.Select(q => q.Number).ToList(), numbered.Select(q => q.Question.Text.Trim()).ToList());
    }

    public static HashSet<string> AnsweredWithoutModel(MultivocalPlan plan, IReadOnlyList<PaperResult> results) =>
        plan.Numbered().Select(q => q.Number).Where(n => !results.Any(r => r.Question == n && r.Kind == "theme")).ToHashSet();

    private static async Task<DiscussionWithAnswers> DiscussAsync(IChatCompletionService chat, WritingProfile profile, MultivocalPlan plan, string goal,
        IReadOnlyList<SynthesisSection> results, ReviewEvidence evidence, int referenceCount, IReadOnlyCollection<string> unanswered, Action<string> warn)
    {
        var (_, texts) = Questions(plan);
        var written = new DiscussionWithAnswers("", null);
        for (int attempt = 1; attempt <= DiscussionTries && written.Text.Length == 0; attempt++)
        {
            if (attempt > 1) warn("The discussion is written again, once, after its answer failed the checks.");
            using (LlmStage.Begin("discussion"))
                written = await ReviewWriter.WriteDiscussionAndAnswersAsync(chat, profile, plan.Topic, goal, results, evidence, referenceCount, warn, texts, unanswered);
        }
        return written;
    }

    public static List<QuestionAnswer> Answers(MultivocalReportInput input, IReadOnlyList<PaperResult> results, IReadOnlyList<string>? written)
    {
        var plan = input.Planned.Plan;
        var without = AnsweredWithoutModel(plan, results);
        return plan.Numbered().Select((q, i) =>
        {
            var answer = new QuestionAnswer { Question = q.Number, QuestionText = q.Question.Text.Trim() };
            if (MultivocalPaperParts.AnsweredInCode(q.Question.Type)) answer.Text = MultivocalPaperParts.CodeAnswerSummary(input, q.Number);
            else if (without.Contains(q.Number)) answer.Text = input.Synthesis.Unanswered.Contains(q.Number) ? NoSourceText : NoThemeText;
            else if (written is { } w && i < w.Count && !string.IsNullOrWhiteSpace(w[i])) (answer.Kind, answer.Text) = ("written", w[i]);
            else answer.Text = AnswerUnwrittenText;
            return answer;
        }).ToList();
    }

    private static async Task CloseAsync(IChatCompletionService chat, WritingProfile profile, MultivocalReportInput input, MultivocalPaperFile file, string goal,
        IReadOnlyList<SynthesisSection> results, ReviewEvidence evidence, int referenceCount, int sectionsWritten, Action<string> warn)
    {
        var plan = input.Planned.Plan;
        var (_, texts) = Questions(plan);
        var closing = await ReviewWriter.WriteClosingAsync(chat, profile, plan.Topic, goal, FrontMatterFacts(input, sectionsWritten), results, file.Discussion,
            evidence, referenceCount, warn, texts, AnsweredWithoutModel(plan, file.Results), file.Answers.Select(a => a.Text).ToList());
        if (closing == null) return;
        (file.Limitations, file.Implications, file.FutureResearch, file.Conclusion) = (closing.EvidenceLimitations, closing.Implications, closing.FutureResearch, closing.Conclusion);
    }
}
