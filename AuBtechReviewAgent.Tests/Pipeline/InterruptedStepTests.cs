using System.Text.Json;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #981: run 440d4b47 was writing its fifth theme when the server restarted, and its page then said it stopped at
/// Evidence, the step the ledger last held. The step is now saved whenever it changes, and the restart check reads it back.
/// </summary>
public class InterruptedStepTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "interrupted-step-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private static readonly List<string> Plan = RunProgress.Plan(false, false);

    private static ReviewStats Stats(string step, double fraction = 0) =>
        new() { ProcessingStage = PrismaReviewEngine.StageSynthesizing, ProgressPlan = Plan, ProgressStep = step, ProgressFraction = fraction };

    [Fact]
    public void TheSavedStepReplacesAStepTheLedgerHasNotCaughtUpWith()
    {
        Directory.CreateDirectory(_root);
        RunStepFile.Save(_root, Stats(RunProgress.Synthesis, 0.6));

        var ledger = Stats(RunProgress.Extraction, 1);
        Assert.True(RunStepFile.ApplyTo(_root, ledger));
        Assert.Equal((RunProgress.Synthesis, 0.6), (ledger.ProgressStep, ledger.ProgressFraction));
        Assert.Equal("Writing", RunStepFile.StepTitle(ledger, PrismaReviewEngine.StageSynthesizing));

        // A ledger that is further along keeps its own step.
        var ahead = Stats(RunProgress.Checking, 0.1);
        Assert.False(RunStepFile.ApplyTo(_root, ahead));
        Assert.Equal(RunProgress.Checking, ahead.ProgressStep);
    }

    [Fact]
    public void NoFileABrokenFileOrNoFolderChangesNothing()
    {
        RunStepFile.Save(Path.Join(_root, "missing"), Stats(RunProgress.Synthesis)); // no folder: skipped, no throw
        var stats = Stats(RunProgress.Extraction);
        Assert.False(RunStepFile.ApplyTo(_root, stats));
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Join(_root, RunStepFile.FileName), "{ not json");
        Assert.False(RunStepFile.ApplyTo(_root, stats));
        Assert.Equal(RunProgress.Extraction, stats.ProgressStep);
        Assert.Null(RunStepFile.StepTitle(new ReviewStats(), PrismaReviewEngine.StageSynthesizing));
    }

    [Fact]
    public void ARunInterruptedWhileWritingSaysSoInItsLedgerAndMessage()
    {
        var engine = new PrismaReviewEngine("m", "", null, null, null, new RunsOptions()) { WorkspaceRoot = _root };
        var runId = Guid.NewGuid();
        string folder = Path.Join(_root, runId.ToString("N"));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Join(folder, "transparent-process.json"), JsonSerializer.Serialize(new ReviewState { Stats = Stats(RunProgress.Extraction, 1) }));
        RunStepFile.Save(folder, Stats(RunProgress.Synthesis, 0.7));

        Assert.Equal(1, engine.MarkInterruptedRuns());

        var marked = engine.LoadState(runId)!;
        Assert.Equal(PrismaReviewEngine.StageInterrupted, marked.Stats.ProcessingStage);
        Assert.Equal(RunProgress.Synthesis, marked.Stats.ProgressStep);
        Assert.Equal(ReviewSteps.Writing, ReviewSteps.Current(marked.Stats, marked.Stats.ProcessingStage));
        Assert.Equal("The server restarted while this run was in progress, so it could not finish. Please start it again. It stopped at the Writing step.", marked.FailureMessage);
    }
}
