using System.Text.Json;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #980: a run records the server's memory as each step begins, in its ledger and in progress-step.json, and a
/// run stopped by a restart gets the last reading into its ledger.
/// </summary>
public class MemoryTraceTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "memory-trace-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private static readonly MemoryReading Writing = new(RunProgress.Synthesis, new DateTime(2026, 12, 4, 9, 29, 0, DateTimeKind.Utc), 1450, 610, 1500);

    [Fact]
    public void TheStepFileKeepsTheReadingAndAFileWithoutOneGivesNone()
    {
        Directory.CreateDirectory(_root);
        Assert.Null(RunStepFile.LastMemory(_root));
        RunStepFile.Save(_root, new ReviewStats { ProgressStep = RunProgress.Synthesis }, Writing);
        Assert.Equal(Writing, RunStepFile.LastMemory(_root));
        RunStepFile.Save(_root, new ReviewStats { ProgressStep = RunProgress.Checking });
        Assert.Null(RunStepFile.LastMemory(_root));
    }

    [Fact]
    public void AStepWithoutStatsKeepsItsReadingAndIsNotTakenForASystematicStep()
    {
        Directory.CreateDirectory(_root);
        RunStepFile.Save(_root, "Extracting", Writing);
        Assert.Equal(Writing, RunStepFile.LastMemory(_root));
        var stats = new ReviewStats { ProgressPlan = RunProgress.Plan(false, false), ProgressStep = RunProgress.Extraction };
        Assert.False(RunStepFile.ApplyTo(_root, stats)); // "Extracting" is a multivocal step, not one of the systematic plan
        Assert.Equal(RunProgress.Extraction, stats.ProgressStep);
        RunStepFile.Save(Path.Join(_root, "missing"), "Writing the paper", Writing); // no folder: skipped, no throw
    }

    [Fact]
    public void AnInterruptedRunGetsTheLastReadingOnce()
    {
        var engine = new PrismaReviewEngine("m", "", null, null, null, new RunsOptions()) { WorkspaceRoot = _root };
        var runId = Guid.NewGuid();
        string folder = Path.Join(_root, runId.ToString("N"));
        Directory.CreateDirectory(folder);
        var earlier = new MemoryReading(RunProgress.Extraction, Writing.Utc.AddMinutes(-3), 900, 400, 950);
        var state = new ReviewState
        {
            Stats = new ReviewStats { ProcessingStage = PrismaReviewEngine.StageSynthesizing, ProgressPlan = RunProgress.Plan(false, false), ProgressStep = RunProgress.Extraction },
            MemoryReadings = { earlier },
        };
        File.WriteAllText(Path.Join(folder, "transparent-process.json"), JsonSerializer.Serialize(state));
        RunStepFile.Save(folder, new ReviewStats { ProgressStep = RunProgress.Synthesis }, Writing);

        Assert.True(engine.MarkInterrupted(runId, "Stopped."));
        Assert.Equal(new[] { earlier, Writing }, engine.LoadState(runId)!.MemoryReadings);
    }

    [Fact]
    public async Task AFakeRunRecordsAReadingAtEachStepItReached()
    {
        var run = await ModuleKit.RunAsync("systematic");
        var state = JsonSerializer.Deserialize<ReviewState>(run.Archive["transparent-process.json"])!;

        Assert.Contains(state.MemoryReadings, r => r.Step == RunProgress.Search);
        Assert.Contains(state.MemoryReadings, r => r.Step == RunProgress.Synthesis);
        Assert.All(state.MemoryReadings, r => Assert.True(r.WorkingSetMb > 0));
        Assert.NotNull(RunStepFile.LastMemory(run.Folder));
    }
}
