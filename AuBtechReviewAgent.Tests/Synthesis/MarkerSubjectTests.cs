using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #950, run 07eda61c: the answer to RQ2 ended on "[7] demonstrates" after a semicolon and listed a systematic review
/// among frameworks. A sentence or clause with a bare marker as its subject is sent back, and the answers name a review as one.
/// Issue #1342, run eba2ba51: markers joined by "and" ("In contrast, [1] and [4] frame ...") are a subject too.
/// </summary>
public class MarkerSubjectTests
{
    [Theory]
    [InlineData("The evidence covers security compliance gains [1]; [7] demonstrates budget bound preservation.", "[7] demonstrates")]
    [InlineData("[9] describes a remedy.", "[9] describes")]
    [InlineData("Costs rose [2]. [3, 4] report fewer faults.", "[3, 4] report")]
    [InlineData("Two results stand out: [5] reported fewer faults.", "[5] reported")]
    [InlineData("Based on abstract-only evidence, [1] suggests a layered architecture.", "[1] suggests")]
    [InlineData("In contrast, [1] and [4] frame the problem as the reliability of the knowledge.", "[1] and [4] frame")]
    [InlineData("[2], [5] and [6] also report fewer faults.", "[2], [5] and [6] report")]
    [InlineData("In short, [2] and [3] show more.", "[2] and [3] show")]
    [InlineData("Costs rose [1]; [2] and [3] agree.", "[2] and [3] agree")]
    [InlineData("An earlier systematic review [1] reports persistent challenges in interpretability, and [12] reports significant gaps in explainability.", "[12] reports")]
    [InlineData("Costs rose in one plant [1], while [2] reported a fall.", "[2] reported")]
    [InlineData("Costs rose in one plant whereas [2] finds a fall.", "[2] finds")]
    public void ABareMarkerAsTheSubjectIsSentBack(string text, string quoted)
    {
        string? problem = ReviewWriter.MarkerSubjectProblem(text, "answer 2");

        Assert.NotNull(problem);
        Assert.StartsWith("answer 2: ", problem);
        Assert.Contains($"(\"{quoted}\")", problem);
        Assert.Contains("a case study", problem);
    }

    [Theory]
    [InlineData("Budget bounds are preserved [7].")]
    [InlineData("A case study [4] identifies scenario generation.")]
    [InlineData("Smith et al. [7] show that budgets hold.")]
    [InlineData("Study [9] describes a remedy.")]
    [InlineData("Costs rose [1] and [2] in both plants, as [3] and [4] in turn confirm in their trials.")]
    [InlineData("The sources are these: [1], [2] and [3].")]
    [InlineData("Costs rose. [9] Prices fell.")]
    [InlineData("Faults fell in two plants [2] and [3] respectively.")]
    [InlineData("Smith et al. [2] and [3] report fewer faults.")]
    [InlineData("Costs rose [1], and prices fell [2].")]
    [InlineData("Costs rose, and [3] in particular as a case study.")]
    [InlineData("")]
    public void AMarkerAfterItsClaimOrItsNamePasses(string text) =>
        Assert.Null(ReviewWriter.MarkerSubjectProblem(text, "the discussion"));

    [Fact]
    public void TheRuleAsksForTheMarkerAfterTheClaimAndKeepsTheOneNamePerClauseRule()
    {
        string rule = ReviewWriter.MarkerSubjectRule(WritingProfile.Systematic);

        Assert.Contains("Never make a marker the subject of a sentence or clause", rule);
        Assert.Contains("\"Li et al. identify X [4]\"", rule);
        Assert.DoesNotContain("write \"[4] identifies X\"", rule);
    }

    [Fact]
    public void TheAnswersRuleNamesEachReviewOnlyWhenTheRunIncludedOne()
    {
        var none = new ReviewEvidence { BaseFacts = "3 studies." };
        var one = new ReviewEvidence { BaseFacts = "3 studies.", SecondaryStudies = new Dictionary<int, string> { [3] = "systematic review" } };
        var two = new ReviewEvidence { BaseFacts = "3 studies.", SecondaryStudies = new Dictionary<int, string> { [7] = "survey", [2] = "meta-analysis" } };

        Assert.Equal("", ReviewWriter.AnswerReviewsRule(none, WritingProfile.Systematic));
        Assert.Contains("name [3] (systematic review) as a review", ReviewWriter.AnswerReviewsRule(one, WritingProfile.Systematic));
        Assert.Contains("never as a framework, tool or primary study", ReviewWriter.AnswerReviewsRule(one, WritingProfile.Systematic));
        Assert.Contains("name [2] (meta-analysis), [7] (survey) as reviews", ReviewWriter.AnswerReviewsRule(two, WritingProfile.Systematic));
    }
}
