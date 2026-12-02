using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Check 12 of the self-check (issue #847): an answer or conclusion that claims more than its certainty is a note, never a fault.</summary>
public class PaperSelfCheckClaimsTests
{
    private static PaperCheckInput Input(string answer1, string answer2, string conclusion, string? level1 = "low", string? level2 = "high") => new()
    {
        Parts = new()
        {
            new("researchAnswer1", "Answer to RQ1", PaperPartKind.Answer, answer1),
            new("researchAnswer2", "Answer to RQ2", PaperPartKind.Answer, answer2),
            new("conclusionItem", "Conclusion", PaperPartKind.Conclusion, conclusion),
        },
        Questions = new()
        {
            new("RQ1", "How do agents recover?", answer1, level1),
            new("RQ2", "Which logs are kept?", answer2, level2),
        },
    };

    [Fact]
    public void HedgedAnswersAndAConclusionPass()
    {
        var check = PaperSelfCheck.ClaimStrengthCheck(Input("Studies suggest faster recovery [1].", "Studies show that logs are kept [2].", "Logging may help recovery."));

        Assert.Equal("claim-strength", check.Id);
        Assert.Equal(CheckOutcome.Pass, check.Outcome);
        Assert.Equal("No answer or conclusion claims more than its certainty (2 rated answers).", check.Summary);
    }

    [Fact]
    public void AStrongVerbUnderLowCertaintyIsANoteAndTheConclusionIsHeldToTheWeakestAnswer()
    {
        var check = PaperSelfCheck.ClaimStrengthCheck(Input("Studies show faster recovery [1].", "Studies show that logs are kept [2].", "Logging demonstrates faster recovery."));

        Assert.Equal(CheckOutcome.Note, check.Outcome);
        Assert.Equal("2 sentences use a verb stronger than the certainty of its evidence.", check.Summary);
        Assert.Equal(new[] { "Answer to RQ1", "Conclusion" }, check.Evidence.Select(e => e.Part));
        Assert.Equal("Says \"show\", but the evidence is rated low certainty.", check.Evidence[0].Detail);
    }

    [Fact]
    public void AVerbAboutThePaperANegationOrAQuoteDoesNotCount()
    {
        var check = PaperSelfCheck.ClaimStrengthCheck(Input(
            "Table 2 shows the studies [1]. No study proves faster recovery [1]. One team wrote that logs \"prove useful\" [1].", "", ""));

        Assert.Equal(CheckOutcome.Pass, check.Outcome);
    }

    [Fact]
    public void ModerateCertaintyForbidsOnlyProveAndEstablish()
    {
        var check = PaperSelfCheck.ClaimStrengthCheck(Input("Studies show faster recovery [1]. They establish it [1].", "", "", level1: "moderate"));

        var evidence = Assert.Single(check.Evidence);
        Assert.Equal("They establish it [1].", evidence.Text);
    }

    [Fact]
    public void WithoutRatedAnswersThereIsNothingToHoldTheVerbsTo()
    {
        var check = PaperSelfCheck.ClaimStrengthCheck(Input("Studies prove it [1].", "", "It is proven.", level1: null, level2: null));

        Assert.Equal(CheckOutcome.Pass, check.Outcome);
        Assert.StartsWith("No answer has a certainty rating", check.Summary);
    }
}
