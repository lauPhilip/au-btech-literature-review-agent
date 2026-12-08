using System.Collections.Generic;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #1337 (run eba2ba51): the discussion said "The certainty behind each of the four answers is rated low." while one
/// answer was rated very low, and printed "The evidence base comprises 12 sources, of which 2 are not empirical." twice.
/// </summary>
public class DiscussionCertaintyLevelTests
{
    private static readonly AnswerCertainty[] Razaq =
        { new("RQ1", "very low"), new("RQ2", "low"), new("RQ3", "low"), new("RQ4", "low") };

    private const string RunEba2ba51 =
        "The themes diverge where approaches frame the problem differently.\n\n" +
        "The certainty behind each of the four answers is rated low. The evidence base comprises 12 sources, of which 2 are not empirical. " +
        "These results describe associations within specific industrial settings.";

    [Fact]
    public void Run_eba2ba51sSentenceIsSentBackWithTheRatedLevels()
    {
        string? problem = ReviewWriter.OneLevelForAllProblem(RunEba2ba51, Razaq, "the discussion");
        Assert.NotNull(problem);
        Assert.Contains("\"The certainty behind each of the four answers is rated low.\"", problem);
        Assert.Contains("RQ1 very low; RQ2 low; RQ3 low; RQ4 low", problem);
    }

    [Theory]
    [InlineData("The certainty behind each of the four answers is rated low or very low.")]
    [InlineData("Three answers are of low certainty and one of very low certainty.")]
    [InlineData("All four answers rest on studies read from the abstract only.")]
    [InlineData("The low accuracy of each system was reported [3].")]
    public void ASentenceThatNamesEveryRatedLevelOrNoneForAllPasses(string sentence) =>
        Assert.Null(ReviewWriter.OneLevelForAllSentence(sentence, Razaq));

    [Fact]
    public void OneLevelThatDiffersFromASharedRatingIsCaught()
    {
        var allLow = new[] { new AnswerCertainty("RQ1", "low"), new AnswerCertainty("RQ2", "low") };
        Assert.NotNull(ReviewWriter.OneLevelForAllSentence("Both answers are of moderate certainty.", allLow));
        Assert.Null(ReviewWriter.OneLevelForAllSentence("Both answers are of low certainty.", allLow));
        Assert.Null(ReviewWriter.OneLevelForAllSentence("Both answers are of low certainty.", null));
    }

    [Fact]
    public void AnUncitedSentenceIsDroppedAndACitedOneKeptWithANote()
    {
        var notes = new List<string>();
        string text = ReviewWriter.DropOneLevelForAll(RunEba2ba51, Razaq, "the discussion", notes);
        Assert.DoesNotContain("rated low.", text);
        Assert.StartsWith("The themes diverge", text);
        Assert.Contains("\n\nThe evidence base comprises", text);
        Assert.Contains("was dropped in code", Assert.Single(notes));

        notes.Clear();
        const string cited = "Each answer is of low certainty, as the designs of [2] and [4] differ.";
        Assert.Equal(cited, ReviewWriter.DropOneLevelForAll(cited, Razaq, "the discussion", notes));
        Assert.Contains("a cited sentence was kept", Assert.Single(notes));
    }

    [Fact]
    public void ALaterExactRepeatIsLeftOut()
    {
        const string text = "The evidence base comprises 12 sources, of which 2 are not empirical. Knowledge graphs ground the outputs [10].\n\n" +
                            "The certainty is rated low.\nThe evidence base comprises 12 sources, of which 2 are not empirical.\n\nNew paragraph. New paragraph.";
        var notes = new List<string>();
        string kept = ReviewWriter.DropExactRepeats(text, "the discussion", notes);
        Assert.Equal("The evidence base comprises 12 sources, of which 2 are not empirical. Knowledge graphs ground the outputs [10].\n\n" +
                     "The certainty is rated low.\n\nNew paragraph. New paragraph.", kept);
        Assert.Contains("repeated an earlier one word for word", Assert.Single(notes));
    }

    [Fact]
    public void ATextWithoutRepeatsIsReturnedAsItWas()
    {
        const string text = "One finding [1].\n\nAnother finding [2].";
        Assert.Same(text, ReviewWriter.DropExactRepeats(text, "the discussion", new List<string>()));
    }
}
