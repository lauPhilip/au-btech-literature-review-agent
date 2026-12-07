using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #968: the conclusion is one or two paragraphs of flowing prose that answer the research questions in turn,
/// without them as headings, labels or a list, and that state only what the results and the discussion found. Issue
/// #1201: it answers every question, since it stands in for the printed answers.
/// </summary>
public class ConclusionShapeTests
{
    private static readonly string[] Questions = { "How do agent loops recover from tool failures?", "Which oversight mechanisms do agent frameworks use?" };

    private const string Known =
        "Agent loops recover from tool failures through supervisor checks and retries [1]. Agent frameworks log every action for human audit [2]. " +
        "The evidence is a single simulation study and one case study of moderate certainty.";

    private const string Prose =
        "On the evidence of a single simulation study, agent loops may recover from tool failures through supervisor checks and retries. " +
        "For oversight, agent frameworks log every action for human audit, as a case study suggests.";

    [Fact]
    public void ProseThatAnswersTheQuestionsInTurnFromWhatWasFoundPasses()
    {
        Assert.Null(ReviewWriter.ConclusionShapeProblem(Prose, Questions, Known));
        Assert.Null(ReviewWriter.ConclusionShapeProblem(Prose.Replace(" For oversight", "\n\nFor oversight"), Questions, Known));
    }

    [Theory]
    [InlineData("RQ1: agent loops may recover through supervisor checks.", "labels an answer with \"RQ1\"")]
    [InlineData("Research question 2 is answered by audit logs.", "labels an answer with \"Research question 2\"")]
    [InlineData("**How do agent loops recover?** Through supervisor checks.", "list item or a heading")]
    [InlineData("Agent loops recover in two ways:\n- supervisor checks\n- retries", "list item or a heading")]
    [InlineData("How do agent loops recover? Through supervisor checks.", "repeats none of them")]
    [InlineData("As to how do agent loops recover from tool failures, supervisor checks help.", "repeats the research question")]
    public void ALabelAListOrARepeatedQuestionIsSentBack(string conclusion, string expected) =>
        Assert.Contains(expected, ReviewWriter.ConclusionShapeProblem(conclusion, Questions, Known));

    [Fact]
    public void MoreThanTwoParagraphsANewReferenceANewClaimOrAMissedQuestionAreSentBack()
    {
        Assert.Contains("3 paragraphs", ReviewWriter.ConclusionShapeProblem("Agent loops recover.\n\nFrameworks log actions.\n\nAudit helps.", Questions, Known));
        Assert.Contains("cites [3], which the results and the discussion do not cite", ReviewWriter.ConclusionShapeProblem("Agent loops recover through supervisor checks [3].", Questions, Known));

        // Run b0ead76c: the closing paragraph added the review's own reading, which no part before it says.
        string added = Prose + " Together, these suggest a potential pattern of embedding fault tolerance directly within operational decision loops.";
        Assert.Contains("uses words that no part before it uses (potential, pattern, embedding", ReviewWriter.ConclusionShapeProblem(added, Questions, Known));

        // Issue #1201, run 71a8ec8c: the conclusion answered the first question and left out the others.
        const string firstOnly = "On the evidence of a single simulation study, agent loops may recover from tool failures through supervisor checks and retries. " +
            "The retries rest on a single simulation study.";
        Assert.Contains("does not answer research question 2 (\"Which oversight mechanisms do agent frameworks use?\")", ReviewWriter.ConclusionShapeProblem(firstOnly, Questions, Known));
        Assert.Empty(ReviewWriter.UnansweredQuestions(firstOnly, Questions.Take(1).ToList()));
        Assert.Equal(new[] { 1 }, ReviewWriter.UnansweredQuestions(firstOnly, Questions));
        Assert.Empty(ReviewWriter.UnansweredQuestions(Prose, Questions));
    }

    [Fact]
    public void TheRuleIsOffByDefaultAndNamesWhatCodeChecks()
    {
        Assert.False(new WritingProfile().ConclusionAnswersQuestions);
        string rule = ReviewWriter.ConclusionProseRule(true);
        Assert.Contains("one or two paragraphs of flowing prose", rule);
        Assert.Contains("answering the research questions in turn, in their order", rule);
        Assert.Contains("never label an answer with its id (such as \"RQ1\")", rule);
        Assert.DoesNotContain("research questions", ReviewWriter.ConclusionProseRule(false));
    }
}
