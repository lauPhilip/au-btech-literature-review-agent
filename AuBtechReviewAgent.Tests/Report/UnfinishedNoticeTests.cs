using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #981: the archive of an interrupted run held a main.tex whose abstract and results read "Pending" with nothing
/// to say the run had not finished. The paper of an unfinished run now opens with a plain notice naming the step.
/// </summary>
public class UnfinishedNoticeTests
{
    private static ReviewState State(string stage, string step = "") => new()
    {
        Stats = new ReviewStats { ProcessingStage = stage, ProgressPlan = RunProgress.Plan(false, false), ProgressStep = step, ProgressFraction = 0.5 },
    };

    [Fact]
    public void AnInterruptedRunNamesTheStepItStoppedAt() =>
        Assert.Equal("This review did not finish. The run was interrupted at the Writing step, so the parts it did not reach read \"Pending\". This file is a record of the run, not a finished review.",
            PrismaReviewEngine.UnfinishedNotice(State(PrismaReviewEngine.StageInterrupted, RunProgress.Synthesis)));

    [Fact]
    public void AFailedOrCancelledRunSaysHowItStoppedAndAStepIsLeftOutWhenNoneIsKnown()
    {
        Assert.StartsWith("This review did not finish. The run stopped with an error at the Evidence step,", PrismaReviewEngine.UnfinishedNotice(State(PrismaReviewEngine.StageFailed, RunProgress.Extraction)));
        Assert.StartsWith("This review did not finish. The run was cancelled, so", PrismaReviewEngine.UnfinishedNotice(State(PrismaReviewEngine.StageCancelled)));
    }

    [Fact]
    public void AFinishedOrRunningRunHasNoNotice()
    {
        Assert.Null(PrismaReviewEngine.UnfinishedNotice(State(PrismaReviewEngine.StageComplete, RunProgress.Done)));
        Assert.Null(PrismaReviewEngine.UnfinishedNotice(State(PrismaReviewEngine.StageSynthesizing, RunProgress.Synthesis)));
        Assert.Null(PrismaReviewEngine.UnfinishedNotice(null));
    }

    [Fact]
    public void MainTexOpensWithTheNoticeBeforeTheTitleAndOnlyWhenThereIsOne()
    {
        string notice = PrismaReviewEngine.UnfinishedNotice(State(PrismaReviewEngine.StageInterrupted, RunProgress.Synthesis))!;
        string tex = PaperLatex.Build(new ReviewPaper { Title = "Agent safety", UnfinishedNotice = notice });
        int document = tex.IndexOf(@"\begin{document}", StringComparison.Ordinal);
        int box = tex.IndexOf(@"\fbox{", StringComparison.Ordinal);
        int title = tex.IndexOf("Agent safety", document, StringComparison.Ordinal);
        Assert.True(document < box && box < title);
        Assert.Contains("This review did not finish. The run was interrupted at the Writing step", tex);

        Assert.DoesNotContain(@"\fbox{", PaperLatex.Build(new ReviewPaper { Title = "Agent safety" }));
    }
}
