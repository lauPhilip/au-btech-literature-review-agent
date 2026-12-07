using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Checks 2, 3 and 6 of the self-check: the answers, the closing parts and the coverage of the included studies.</summary>
public class PaperSelfCheckPaperTests
{
    private const string Long = "The findings agree on the main point, and they leave the question of scale open for now and for later work.";

    private static PaperCheckInput Complete(string? answer1 = null, string discussion = "Audit logs and defect cuts go together in these studies, and the two themes point the same way for teams [1, 3].",
        string conclusion = Long, bool answersInConclusion = false) =>
        SelfCheckPaper.Input(discussion: discussion, answer1: answer1, limitations: Long, implications: Long, future: Long, conclusion: conclusion, answersInConclusion: answersInConclusion);

    [Fact]
    public void ACitedAnswerPassesAndAConclusionThatStandsInForItMustAnswerToo()
    {
        Assert.Equal(CheckOutcome.Pass, SelfCheckPaper.Check(Complete(), "answers").Outcome);
        PaperCheck WithTwoQuestions(string conclusion)
        {
            var input = Complete(conclusion: conclusion, answersInConclusion: true);
            input.Questions.Add(new("RQ2", "Which oversight do audit logs give?", "Audit logs support governance [3]."));
            return SelfCheckPaper.Check(input, "answers");
        }
        Assert.Equal(CheckOutcome.Pass, WithTwoQuestions("Agents reduce defects in both studies, and audit logs give teams oversight.").Outcome);

        // Issue #1201: the answers are not printed, and the conclusion answers the first question only.
        var missed = WithTwoQuestions("Agents reduce defects in both studies that measured them.");
        Assert.Equal(CheckOutcome.Fault, missed.Outcome);
        var evidence = Assert.Single(missed.Evidence);
        Assert.Equal(("RQ2", "conclusionItem"), (evidence.Part, evidence.Field));
        Assert.Contains("the conclusion that stands in for them does not answer this question", evidence.Detail);
    }

    [Fact]
    public void AnAnswerThatSaysWhyItCannotAnswerIsANote()
    {
        var check = SelfCheckPaper.Check(Complete("None of the findings of the included studies bears on this question, so the review cannot answer it from its evidence."), "answers");

        Assert.Equal(CheckOutcome.Note, check.Outcome);
        Assert.Equal("RQ1", Assert.Single(check.Evidence).Part);
    }

    [Fact]
    public void AnEmptyOrUncitedAnswerIsAFault()
    {
        Assert.Equal(CheckOutcome.Fault, SelfCheckPaper.Check(Complete(" "), "answers").Outcome);
        var uncited = SelfCheckPaper.Check(Complete("Agents reduce defects."), "answers");
        Assert.Equal(CheckOutcome.Fault, uncited.Outcome);
        Assert.Contains("cites no study", uncited.Evidence[0].Detail);
    }

    [Fact]
    public void AReviewWithoutQuestionsPassesTheAnswersCheck()
    {
        var input = Complete();
        input.Questions.Clear();

        Assert.Equal(CheckOutcome.Pass, SelfCheckPaper.Check(input, "answers").Outcome);
    }

    [Fact]
    public void AllClosingPartsPresentPasses()
    {
        var check = SelfCheckPaper.Check(Complete(), "parts");

        Assert.Equal(CheckOutcome.Pass, check.Outcome);
        Assert.Equal("All 5 parts are there.", check.Summary);
    }

    [Fact]
    public void AMissingPartThePaperDoesNotMentionIsAFault()
    {
        var check = SelfCheckPaper.Check(SelfCheckPaper.Input(discussion: Long), "parts");

        Assert.Equal(CheckOutcome.Fault, check.Outcome);
        Assert.Equal(4, check.Evidence.Count);
        Assert.Contains("does not say so", check.Evidence[0].Detail);
    }

    [Fact]
    public void AMissingPartThePaperOwnsUpToIsANote()
    {
        var check = SelfCheckPaper.Check(SelfCheckPaper.Input(discussion: Long + " The limitations, implications and future research could not be written.",
            conclusion: "Agents cut defects when they are supervised, and governance layers keep that oversight auditable for teams."), "parts");

        Assert.Equal(CheckOutcome.Note, check.Outcome);
        Assert.Equal("3 parts are missing.", check.Summary);
    }

    [Fact]
    public void ANoticeInPlaceOfTheConclusionCountsAsAMissingConclusionAndIsAFault()
    {
        // Issue #803: the Conclusion section holds the answers and this notice, so the part is not empty but there is no conclusion.
        var notice = "The conclusion, the limitations of the evidence, the implications and the directions for future research could not be written: the language model's answer failed the checks in code on every try.";
        var check = SelfCheckPaper.Check(SelfCheckPaper.Input(discussion: Long, conclusion: notice), "parts");

        Assert.Equal(CheckOutcome.Fault, check.Outcome);
        Assert.Equal("4 parts are missing.", check.Summary);
        Assert.Equal(4, check.Evidence.Count);
        Assert.Contains(check.Evidence, e => e.Part == "Conclusion" && e.Detail.Contains("without a conclusion"));
        Assert.All(check.Evidence.Where(e => e.Part != "Conclusion"), e => Assert.Contains("the paper says a part could not be written", e.Detail));
    }

    [Fact]
    public void TheDiscussionsOwnNoticeCountsAsAMissingDiscussionAndIsANote()
    {
        // Issue #943: in run 07eda61c the discussion was only this notice, and the check said all five parts were there.
        var check = SelfCheckPaper.Check(SelfCheckPaper.Input(discussion: PrismaReviewEngine.DiscussionUnwrittenText,
            limitations: Long, implications: Long, future: Long, conclusion: Long), "parts");

        Assert.Equal(CheckOutcome.Note, check.Outcome);
        Assert.Equal("1 part is missing.", check.Summary);
        var missing = Assert.Single(check.Evidence, e => e.Detail.Contains("is missing"));
        Assert.Equal("The discussion is missing, and the paper says a part could not be written.", missing.Detail);
        Assert.Equal(CheckOutcome.Pass, PaperSelfCheck.EarlierReviewsCheck(new PaperCheckInput
        {
            Parts = new() { new("discussionItem", "Discussion", PaperPartKind.Discussion, PrismaReviewEngine.DiscussionUnwrittenText) },
            SecondaryStudies = new Dictionary<int, string> { [3] = "systematic review" },
        }).Outcome);
    }

    [Fact]
    public void AConclusionThatSaysSomethingIsMissingFromTheEvidenceIsStillAConclusion()
    {
        var check = SelfCheckPaper.Check(SelfCheckPaper.Input(discussion: Long, conclusion: "Long-term evidence is missing, so the review can only say that supervision seems to help agents recover."), "parts");

        Assert.DoesNotContain(check.Evidence, e => e.Part == "Conclusion");
    }

    [Fact]
    public void EveryStudyCitedPasses()
    {
        var check = SelfCheckPaper.Check(Complete(), "coverage");

        Assert.Equal(CheckOutcome.Pass, check.Outcome);
        Assert.Equal("4 of 4 studies cited.", check.Summary);
    }

    [Fact]
    public void AnUncitedStudyIsANoteWithItsReasonAndAFaultWithout()
    {
        var input = SelfCheckPaper.Input(theme1: "Agents cut defects by 41% [1].");
        Assert.Equal(CheckOutcome.Fault, SelfCheckPaper.Check(input, "coverage").Outcome);

        input.NotCitedReasons[2] = "placed in no theme: it is about design, not safety";
        var check = SelfCheckPaper.Check(input, "coverage");
        Assert.Equal(CheckOutcome.Note, check.Outcome);
        Assert.Equal("[2]", Assert.Single(check.Evidence).Text);
        Assert.Contains("about design", check.Evidence[0].Detail);
    }

    [Fact]
    public void AThemeOnOneStudyNeedsAReason()
    {
        var input = Complete();
        input.Themes.Add(new PaperTheme("Scenarios", new[] { 3 }));
        Assert.Equal(CheckOutcome.Fault, SelfCheckPaper.Check(input, "coverage").Outcome);

        input.Themes[^1] = new PaperTheme("Scenarios", new[] { 3 }, "the only study of scenario tests");
        Assert.Equal(CheckOutcome.Note, SelfCheckPaper.Check(input, "coverage").Outcome);
    }
}
