using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>The RAISE table: its statuses follow the run, as the PRISMA 2020 checklist's do.</summary>
public class RaiseChecklistTests
{
    private static RaiseFacts Full => new()
    {
        ToolVersionKnown = true, ModelKnown = true, CallsRecorded = true, ScreeningKappa = 0.7, CitationsChecked = 12,
        HasProtocol = true, HasReviewLimitations = true,
    };

    private static ChecklistRow Row(RaiseFacts f, string item) => RaiseChecklist.Rows(f).Single(r => r.Item == item);

    [Fact]
    public void AnUnattendedRunIsMarkedNotDoneForHumanOversight()
    {
        var row = Row(Full, "4");
        Assert.Equal(ChecklistStatus.NotDone, row.Status);
        Assert.Contains("an API run never has it", row.Reason);
    }

    [Fact]
    public void ARunWithTheHumanCheckSaysHowManyDecisionsWereChecked()
    {
        var row = Row(Full with { HumanScreeningChecked = true, HumanReviewed = 8, HumanOverrides = 2 }, "4");
        Assert.Equal(ChecklistStatus.InPart, row.Status);
        Assert.Contains("checked 8 screening decisions and changed 2", row.Reason);
    }

    [Fact]
    public void ValidationIsReportedOnlyWithAnAgreementFigureAndACitationCheck()
    {
        Assert.Equal(ChecklistStatus.Reported, Row(Full, "8").Status);
        var noKappa = Row(Full with { ScreeningKappa = null }, "8");
        Assert.Equal(ChecklistStatus.InPart, noKappa.Status);
        Assert.Contains("did not screen every record twice", noKappa.Reason);
        var neither = Row(Full with { ScreeningKappa = null, CitationsChecked = 0 }, "8");
        Assert.Contains("no citation was checked", neither.Reason);
    }

    [Fact]
    public void NamesVersionsAndDatesNeedTheToolTheModelAndTheCallLog()
    {
        Assert.Equal(ChecklistStatus.Reported, Row(Full, "6").Status);
        var row = Row(Full with { ToolVersionKnown = false, CallsRecorded = false }, "6");
        Assert.Equal(ChecklistStatus.InPart, row.Status);
        Assert.Contains("the tool's version or the days and steps of its calls", row.Reason);
    }

    [Fact]
    public void PointsOnlyTheAuthorsCanMeetAreLeftToThem()
    {
        foreach (var item in new[] { "1", "2", "10" }) Assert.Equal(ChecklistStatus.Authors, Row(Full, item).Status);
        Assert.Equal(ChecklistStatus.NotDone, Row(Full with { HasProtocol = false }, "13").Status);
        Assert.DoesNotContain("Limitations of the Review Process", Row(Full with { HasReviewLimitations = false }, "11").Where);
    }

    [Fact]
    public void TheTableIsLatexWithTheReferencesAndOneOptionalSentenceOnTraice()
    {
        string tex = RaiseChecklist.Latex(RaiseChecklist.Rows(Full), "tab:A.6", PaperLatex.Escape);
        Assert.Contains(@"\label{tab:A.6}", tex);
        Assert.Contains("RAISE points for evidence synthesists", tex);
        Assert.Contains("10.17605/OSF.IO/FWAUD", tex.Replace(@"\allowbreak{}", ""));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(tex, "PRISMA-trAIce"));
        Assert.Equal(13, RaiseChecklist.Rows(Full).Count);
    }

    [Fact]
    public void FactsAreFilledFromTheLedger()
    {
        var state = new ReviewState { RunSettings = new RunSettingsRecord { Model = "m", AppVersion = "1.0" }, HumanScreeningReviewRequested = true,
            Stats = { HumanReviewed = 3, HumanOverrides = 1, DualScreened = 5, ScreeningKappa = 0.5, CitationsChecked = 2 } };
        var facts = RaiseFacts.From(state, 4, true, false);
        Assert.True(facts.HumanScreeningChecked && facts.ToolVersionKnown && facts.CallsRecorded);
        Assert.Equal(0.5, facts.ScreeningKappa);
        Assert.Null(RaiseFacts.From(new ReviewState(), 0, false, false).ScreeningKappa);
    }
}
