using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #847: the strength of a claim matches its certainty and the design of the studies behind it.</summary>
public class ClaimStrengthTests
{
    [Theory]
    [InlineData("The studies show that logging helps recovery.", "low", "show")]
    [InlineData("This demonstrates a clear gain.", "very low", "demonstrates")]
    [InlineData("Replay proves the point.", "low", "proves")]
    [InlineData("Supervision establishes safe recovery.", "low", "establishes")]
    [InlineData("Weak logs caused the failures.", "low", "caused")]
    [InlineData("Replay proves the point.", "moderate", "proves")]
    [InlineData("Supervision established safe recovery.", "moderate", "established")]
    [InlineData("LOW-rated work SHOWS little.", "Low", "SHOWS")]
    public void AStrongVerbIsFoundWhenTheRatingForbidsIt(string sentence, string level, string verb) =>
        Assert.Equal(verb, ReviewWriter.StrongVerbUnder(sentence, level));

    [Theory]
    [InlineData("The studies show that logging helps recovery.", "moderate")]
    [InlineData("The studies show that logging helps recovery.", "high")]
    [InlineData("The studies show that logging helps recovery.", null)]
    [InlineData("The studies show that logging helps recovery.", "not rated")]
    [InlineData("The studies suggest that logging helps recovery.", "very low")]
    [InlineData("Logging is associated with faster recovery.", "low")]
    public void NothingIsFoundWhenTheRatingAllowsTheVerbOrTheVerbIsHedged(string sentence, string? level) =>
        Assert.Null(ReviewWriter.StrongVerbUnder(sentence, level));

    [Theory]
    [InlineData("The table shows the designs of the studies.")]
    [InlineData("Table 2 shows the designs of the studies.")]
    [InlineData("Figure 3a shows the themes.")]
    [InlineData("The designs are shown in Table 2.")]
    [InlineData("The themes are shown below.")]
    [InlineData("The diagram below shows the loop.")]
    public void AVerbAboutATableOrAFigureIsNotAClaim(string sentence) =>
        Assert.Null(ReviewWriter.StrongVerbUnder(sentence, "very low"));

    [Theory]
    [InlineData("One study states \"the results show a large effect\" [1].")]
    [InlineData("The authors wrote “this proves the loop” [2].")]
    [InlineData("It was called \"a cause of failure and a proof that it shows\" [3].")]
    public void QuotedTextIsNotTheReviewsOwnVoice(string sentence) =>
        Assert.Null(ReviewWriter.StrongVerbUnder(sentence, "very low"));

    [Theory]
    [InlineData("The evidence does not prove that logging works.")]
    [InlineData("The studies cannot establish a link.")]
    [InlineData("This doesn't demonstrate a gain.")]
    [InlineData("No study showed a gain.")]
    [InlineData("The evidence never established a link.")]
    public void ANegatedVerbClaimsNothing(string sentence) =>
        Assert.Null(ReviewWriter.StrongVerbUnder(sentence, "very low"));

    [Fact]
    public void ANegationInAnEarlierClauseDoesNotCoverALaterVerb()
    {
        Assert.Equal("shows", ReviewWriter.StrongVerbUnder("Two studies do not agree, but one shows a gain.", "low"));
        Assert.Equal("shows", ReviewWriter.StrongVerbUnder("Not all studies agree; one shows a gain.", "low"));
    }

    [Theory]
    [InlineData("The causes of failure differ.")]
    [InlineData("A likely cause is poor logging.")]
    [InlineData("Poor logging is the main cause of failure.")]
    [InlineData("One of the causes of this is cost.")]
    public void CauseAsANounIsNotTheVerb(string sentence) =>
        Assert.Null(ReviewWriter.StrongVerbUnder(sentence, "low"));

    [Fact]
    public void TheVerbListIsWholeWordsOnly()
    {
        Assert.Null(ReviewWriter.StrongVerbUnder("The showcase covered a prototype and an improvement.", "low"));
        Assert.Null(ReviewWriter.StrongVerbUnder("The approval was provisional, and the proof of concept is pending.", "low"));
        Assert.Null(ReviewWriter.StrongVerbUnder("The establishment of a board is pending.", "low"));
    }

    [Fact]
    public void TheProblemQuotesTheSentenceAndNamesTheRatingAndTheWayOut()
    {
        string problem = ReviewWriter.StrongVerbProblem("Logging is useful. The studies show a gain [1].", "low", "answer to RQ1")!;
        Assert.StartsWith("answer to RQ1: \"The studies show a gain [1].\" says \"show\", but the evidence behind it is rated low certainty.", problem);
        Assert.Contains("write \"suggest\", \"is associated with\" or \"may\" instead", problem);
        Assert.Contains("\"prove\" or \"establish\"", ReviewWriter.StrongVerbProblem("It proves a gain.", "moderate", "the conclusion")!);
        Assert.Null(ReviewWriter.StrongVerbProblem("It proves a gain.", "high", "the conclusion"));
        Assert.Null(ReviewWriter.StrongVerbProblem(null, "low", "the conclusion"));
    }

    [Fact]
    public void EachAnswerIsHeldToTheRatingOfItsOwnQuestion()
    {
        var certainty = new[] { new AnswerCertainty("RQ1", "high"), new AnswerCertainty("RQ2", "low"), new AnswerCertainty("RQ3", null) };
        var ids = new[] { "RQ1", "RQ2", "RQ3" };

        Assert.Null(ReviewWriter.AnswerStrengthProblem(new[] { "Studies show a gain.", "Studies suggest a gain.", "Studies show a gain." }, ids, certainty));
        string problem = ReviewWriter.AnswerStrengthProblem(new[] { "Studies show a gain.", "Studies show a gain.", "Studies suggest." }, ids, certainty)!;
        Assert.StartsWith("answer to RQ2:", problem);
        Assert.Null(ReviewWriter.AnswerStrengthProblem(new[] { "Studies show a gain." }, new[] { "RQ1" }, null));
    }

    [Fact]
    public void TheConclusionIsHeldToTheWeakestRatedAnswer()
    {
        Assert.Equal("very low", ReviewWriter.LowestLevel(new[] { new AnswerCertainty("RQ1", "moderate"), new AnswerCertainty("RQ2", "very low"), new AnswerCertainty("RQ3", "high") }));
        Assert.Equal("moderate", ReviewWriter.LowestLevel(new[] { new AnswerCertainty("RQ1", "moderate"), new AnswerCertainty("RQ2", null) }));
        Assert.Null(ReviewWriter.LowestLevel(new[] { new AnswerCertainty("RQ1", null) }));
        Assert.Null(ReviewWriter.LowestLevel(null));
    }

    [Fact]
    public void ThePromptRuleIsOnlyThereWhenAnAnswerIsRated()
    {
        Assert.Equal("", ReviewWriter.ClaimStrengthRule(null, "the conclusion"));
        Assert.Equal("", ReviewWriter.ClaimStrengthRule(new[] { new AnswerCertainty("RQ1", null) }, "the conclusion"));
        string rule = ReviewWriter.ClaimStrengthRule(new[] { new AnswerCertainty("RQ1", "low") }, "the conclusion");
        Assert.Contains("low or very low certainty", rule);
        Assert.Contains("moderate", rule);
        Assert.Contains("Give no reason of your own for a certainty rating", rule); // #1151
        Assert.Contains("Give no reason of your own for a certainty rating", ReviewWriter.AbstractHedgeRule(new[] { new AnswerCertainty("RQ1", "low") }));
    }

    // The design half.

    [Theory]
    [InlineData("A cross-sectional survey of engineers", "", true)]
    [InlineData("semi-structured interviews", "", true)]
    [InlineData("qualitative case study", "", true)]
    [InlineData("design science artefact with case study", "", true)]
    [InlineData("focus group", "", true)]
    [InlineData("controlled experiment", "quantitative_nonrandomized", false)]
    [InlineData("randomised controlled trial", "quantitative_randomized", false)]
    [InlineData("longitudinal case study", "", false)]
    [InlineData("case study with a controlled experiment", "", false)]
    [InlineData("position paper", "not_empirical", false)]
    [InlineData("tool paper", "qualitative", true)]
    [InlineData("tool paper", "quantitative_descriptive", true)]
    [InlineData("tool paper", "quantitative_nonrandomized", false)]
    [InlineData("", "", false)]
    public void ADesignIsReadFromItsNameThenFromTheMmatCategory(string studyType, string category, bool cannot) =>
        Assert.Equal(cannot, StudyDesign.CannotShowCauseOf(new StudyExtraction { StudyType = studyType, AppraisalCategory = category }));

    [Fact]
    public void AStudyWithoutAUsableExtractionHasNoDesign()
    {
        Assert.Null(StudyDesign.CannotShowCauseOf(null));
        Assert.Null(StudyDesign.CannotShowCauseOf(new StudyExtraction { StudyType = "survey", Error = "failed" }));
    }

    private static bool? Survey(int r) => r switch { 1 or 2 => true, 3 => false, _ => null };

    [Theory]
    [InlineData("Logging leads to faster recovery [1].", "leads to")]
    [InlineData("Replay improves trust [1, 2].", "improves")]
    [InlineData("Replay improved trust [1].", "improved")]
    [InlineData("Gates reduce errors, and logs reduced delay [2].", "reduced")]
    [InlineData("Weak logs causes failure [1].", "causes")]
    [InlineData("Oversight resulted in fewer faults [1].", "resulted in")]
    [InlineData("Oversight results   in fewer faults [1].", "results in")]
    public void ACauseClaimOnSurveyDesignsIsFound(string text, string verb)
    {
        string problem = ReviewWriter.DesignClaimProblem(text, Survey, "the subsection")!;
        Assert.Contains($"says \"{verb}\"", problem);
        Assert.Contains("was associated with", problem);
        Assert.Contains("participants reported", problem);
    }

    [Theory]
    [InlineData("Logging leads to faster recovery [3].")]
    [InlineData("Logging leads to faster recovery [1, 3].")]
    [InlineData("Logging leads to faster recovery [4].")]
    [InlineData("Logging leads to faster recovery.")]
    [InlineData("Logging was associated with faster recovery [1].")]
    [InlineData("Participants reported faster recovery [1].")]
    [InlineData("Participants reported reduced stress [1].")]
    [InlineData("The reduced workload was noted [1].")]
    [InlineData("Logging does not lead to faster recovery [1].")]
    [InlineData("The authors wrote \"logging leads to faster recovery\" [1].")]
    [InlineData("The causes of failure differ [1, 2].")]
    public void NoFalseAlarmOnOtherDesignsUncitedNegatedQuotedOrHedgedSentences(string text) =>
        Assert.Null(ReviewWriter.DesignClaimProblem(text, Survey, "the subsection"));

    [Fact]
    public void OnlyTheSentenceThatCitesSurveysIsJudged()
    {
        string text = "A trial found that gates reduce errors [3]. Surveys say that replay improves trust [1].";
        string problem = ReviewWriter.DesignClaimProblem(text, Survey, "the discussion")!;
        Assert.StartsWith("the discussion: \"Surveys say that replay improves trust [1].\"", problem);
        Assert.Contains("([1])", problem);
    }

    [Fact]
    public void TheDesignRuleIsOnlyThereWhenDesignsAreKnown()
    {
        Assert.Equal("", ReviewWriter.DesignClaimRule(false, WritingProfile.Systematic));
        string rule = ReviewWriter.DesignClaimRule(true, WritingProfile.Systematic);
        Assert.Contains("cross-sectional, qualitative, descriptive or case-study", rule);
        Assert.Contains("\"was associated with\" or \"participants reported\"", rule);
    }

    [Theory]
    [InlineData("The evidence is of low certainty, reflecting quantitative nonrandomized designs.", true)]
    [InlineData("The rating reflects varied contexts without a common comparison.", true)]
    [InlineData("Certainty is very low because most studies were small.", true)]
    [InlineData("Moderate-certainty evidence, driven by consistent trials, supports replay.", true)]
    [InlineData("The evidence for these answers is of low certainty.", false)]
    [InlineData("Because most studies were read from the abstract, the evidence is of low certainty.", false)]
    [InlineData("Replay reflects the operators' habits [2].", false)]
    [InlineData("One author wrote \"low certainty because of bias\" [3].", false)]
    public void AReasonGivenForACertaintyRatingIsSentBack(string text, bool sentBack)
    {
        Assert.Equal(sentBack, ReviewWriter.CertaintyReasonSentence(text) != null); // #1151: the recorded reasons are printed in code
        Assert.Equal(sentBack, ReviewWriter.CertaintyReasonProblem("Background. " + text, "the abstract")?.StartsWith("the abstract: \"" + text) == true);
    }
}
