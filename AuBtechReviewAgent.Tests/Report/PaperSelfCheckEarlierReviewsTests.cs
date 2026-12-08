using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #850, check 13: a run that included secondary studies should cite one of them in the discussion; a note when it cites none.
/// Issue #1138: a fault when the protocol excludes secondary studies and the run still included one.</summary>
public class PaperSelfCheckEarlierReviewsTests
{
    private static PaperCheckInput Input(string discussion, params int[] secondary) => new()
    {
        Parts = new() { new("discussionItem", "Discussion", PaperPartKind.Discussion, discussion) },
        SecondaryStudies = secondary.ToDictionary(r => r, r => "systematic review"),
    };

    [Theory]
    [InlineData(new[] { 3 }, "The protocol excludes secondary studies, yet the run included 1 secondary study ([3]).", "[3] is a review")]
    [InlineData(new[] { 3, 5 }, "The protocol excludes secondary studies, yet the run included 2 secondary studies ([3] and [5]).", "[3] and [5] are reviews")]
    public void AnIncludedReviewIsAFaultWhenTheProtocolExcludesSecondaryStudies(int[] secondary, string summary, string detail)
    {
        var input = Input("An earlier systematic review [3] reached the same view [1].", secondary);
        var check = PaperSelfCheck.EarlierReviewsCheck(new PaperCheckInput
        {
            Parts = input.Parts, SecondaryStudies = input.SecondaryStudies, SecondaryExcludedBy = "Studies that are not primary research",
        });

        Assert.Equal(CheckOutcome.Fault, check.Outcome);
        Assert.Equal(summary, check.Summary);
        var evidence = Assert.Single(check.Evidence);
        Assert.Equal("Studies that are not primary research", evidence.Text);
        Assert.Contains(detail, evidence.Detail);
        Assert.Equal(CheckOutcome.Pass, PaperSelfCheck.EarlierReviewsCheck(new PaperCheckInput { Parts = input.Parts, SecondaryExcludedBy = "Studies that are not primary research" }).Outcome);
    }

    [Fact]
    public void ARunWithNoSecondaryStudyPasses()
    {
        var check = PaperSelfCheck.EarlierReviewsCheck(Input("Logs help [1]."));

        Assert.Equal("earlier-reviews", check.Id);
        Assert.Equal(CheckOutcome.Pass, check.Outcome);
        Assert.Contains("no secondary study", check.Summary);
    }

    [Fact]
    public void ADiscussionThatCitesAnEarlierReviewPasses()
    {
        var check = PaperSelfCheck.EarlierReviewsCheck(Input("An earlier systematic review [3] reached the same view as the studies [1].", 3, 5));

        Assert.Equal(CheckOutcome.Pass, check.Outcome);
        Assert.Equal("The discussion cites 1 of the run's 2 earlier reviews ([3]).", check.Summary);
    }

    [Fact]
    public void ADiscussionThatCitesNoneIsANoteWithTheSentenceAndTheReviewsNamed()
    {
        var check = PaperSelfCheck.EarlierReviewsCheck(Input("Logs help recovery [1].", 3, 5));

        Assert.Equal(CheckOutcome.Note, check.Outcome);
        Assert.Equal("The run included 2 secondary studies ([3] and [5]), and the discussion cites none of them.", check.Summary);
        var evidence = Assert.Single(check.Evidence);
        Assert.Equal("discussionItem", evidence.Field);
        Assert.Contains("[3] and [5] are not cited here", evidence.Detail);
    }

    [Fact]
    public void ANeverWrittenDiscussionIsLeftToThePartsCheck()
    {
        Assert.Equal(CheckOutcome.Pass, PaperSelfCheck.EarlierReviewsCheck(Input("", 3)).Outcome);
        Assert.Equal(CheckOutcome.Pass, PaperSelfCheck.EarlierReviewsCheck(new PaperCheckInput { SecondaryStudies = new Dictionary<int, string> { [3] = "meta-analysis" } }).Outcome);
    }
}
