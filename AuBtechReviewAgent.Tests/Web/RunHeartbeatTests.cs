using System.Text.Json;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #851: an instance says it is alive, passes on cancels, clears stray rows, and takes over the runs of an instance that went silent.</summary>
public sealed class RunHeartbeatTests : IDisposable
{
    private static readonly DateTime T0 = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
    private readonly string _root = Path.Join(Path.GetTempPath(), "heartbeat-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private sealed class Instance
    {
        public readonly RunCoordinator Coordinator = new(new RunsOptions { MaxConcurrentRuns = 2 });
        public readonly SharedLine Line;
        public readonly RunHeartbeat Heartbeat;
        public readonly List<Guid> Interrupted = new();

        public Instance(string name, MemoryRunQueue queue, MemoryRunIndex index, Func<DateTime> now)
        {
            Line = new SharedLine(queue, index, name, c => "h:" + c, now, backgroundPump: false);
            Coordinator.UseSharedLine(Line);
            Heartbeat = new RunHeartbeat(Line, Coordinator, (id, _) => { Interrupted.Add(id); return true; });
        }
    }

    [Fact]
    public void ATickRefreshesTheHeartbeatOfTheRunsOfThisInstanceOnly()
    {
        var (queue, index, now) = (new MemoryRunQueue(), new MemoryRunIndex(), T0);
        var a = new Instance("A", queue, index, () => now);
        var id = Guid.NewGuid();
        a.Coordinator.TryAdmit(id, "x");
        var other = Guid.NewGuid();
        index.Upsert(other, "B", T0);

        now = T0.AddSeconds(10);
        Assert.Equal(0, a.Heartbeat.Tick());

        Assert.Equal(now, index.Get(id)!.Heartbeat);
        Assert.Equal(T0, index.Get(other)!.Heartbeat);
    }

    [Fact]
    public void ACancelAskedOnAnotherInstanceReachesTheRunHere()
    {
        var (queue, index) = (new MemoryRunQueue(), new MemoryRunIndex());
        var a = new Instance("A", queue, index, () => T0);
        var id = Guid.NewGuid();
        a.Coordinator.TryAdmit(id, "x");
        var token = a.Coordinator.Register(id);

        Assert.True(index.RequestCancel(id, "not needed"));
        a.Heartbeat.Tick();

        Assert.True(token.IsCancellationRequested);
        Assert.Equal("not needed", a.Coordinator.CancelRequest(id)!.Value.Reason);
    }

    [Fact]
    public void ARowForARunThisInstanceDoesNotHaveIsClearedWithItsPlaceInLine()
    {
        var (queue, index) = (new MemoryRunQueue(), new MemoryRunIndex());
        var a = new Instance("A", queue, index, () => T0);
        var stray = Guid.NewGuid();
        index.Upsert(stray, "A", T0);
        queue.TryEnqueue(stray, "h:x", "A", T0, 5, 5);
        queue.TryClaim("A", 2, 2, T0);

        a.Heartbeat.Tick();

        Assert.Null(index.Get(stray));
        Assert.Equal(0, queue.Claimed() + queue.Waiting());
    }

    [Fact]
    public void ARunWhoseInstanceWentSilentIsTakenOverOnceAndItsSlotIsFreed()
    {
        var (queue, index, now) = (new MemoryRunQueue(), new MemoryRunIndex(), T0);
        var live = new Instance("live", queue, index, () => now);
        var also = new Instance("also", queue, index, () => now);
        var dead = Guid.NewGuid();
        index.Upsert(dead, "dead", T0);
        queue.TryEnqueue(dead, "h:x", "dead", T0, 5, 5);
        Assert.Equal(dead, queue.TryClaim("dead", 2, 2, T0)); // it held a slot

        now = T0.AddSeconds(30);
        Assert.Equal(0, live.Heartbeat.Tick()); // 30 s of silence is not enough
        now = T0.AddMinutes(2);
        int taken = live.Heartbeat.Tick() + also.Heartbeat.Tick();

        Assert.Equal(1, taken);
        Assert.Equal(dead, Assert.Single(live.Interrupted.Concat(also.Interrupted)));
        Assert.Null(index.Get(dead));
        Assert.Equal(0, queue.Claimed());
    }

    [Fact]
    public void TheEngineEndsATakenOverRunAsInterruptedAndLeavesAFinishedRunAlone()
    {
        Directory.CreateDirectory(_root);
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions()) { WorkspaceRoot = _root };
        Guid working = Guid.NewGuid(), finished = Guid.NewGuid();
        foreach (var (id, stage) in new[] { (working, PrismaReviewEngine.StageScreening), (finished, PrismaReviewEngine.StageComplete) })
        {
            Directory.CreateDirectory(Path.Join(_root, id.ToString("N")));
            var state = new ReviewState();
            state.Stats.ProcessingStage = stage;
            File.WriteAllText(Path.Join(_root, id.ToString("N"), "transparent-process.json"), JsonSerializer.Serialize(state));
        }

        Assert.True(engine.MarkInterrupted(working, RunHeartbeat.TakeoverMessage));
        Assert.False(engine.MarkInterrupted(finished, RunHeartbeat.TakeoverMessage));
        Assert.False(engine.MarkInterrupted(Guid.NewGuid(), RunHeartbeat.TakeoverMessage));
        var ended = engine.LoadState(working)!;
        Assert.Equal(PrismaReviewEngine.StageInterrupted, ended.Stats.ProcessingStage);
        Assert.Equal(RunHeartbeat.TakeoverMessage, ended.FailureMessage);
        Assert.Equal(PrismaReviewEngine.StageComplete, engine.LoadState(finished)!.Stats.ProcessingStage);
    }

    [Fact]
    public void ARestartedInstanceDoesNotMarkARunAnotherInstanceIsStillRunning()
    {
        Directory.CreateDirectory(_root);
        var (queue, index) = (new MemoryRunQueue(), new MemoryRunIndex());
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions()) { WorkspaceRoot = _root };
        engine.Coordinator.UseSharedLine(new SharedLine(queue, index, "B", c => "h:" + c, () => T0, backgroundPump: false));
        Guid running = Guid.NewGuid();
        Directory.CreateDirectory(Path.Join(_root, running.ToString("N")));
        var state = new ReviewState();
        state.Stats.ProcessingStage = PrismaReviewEngine.StageScreening;
        File.WriteAllText(Path.Join(_root, running.ToString("N"), "transparent-process.json"), JsonSerializer.Serialize(state));
        index.Upsert(running, "A", T0);

        Assert.Equal(0, engine.MarkInterruptedRuns());
        Assert.Equal(PrismaReviewEngine.StageScreening, engine.LoadState(running)!.Stats.ProcessingStage);
    }
}
