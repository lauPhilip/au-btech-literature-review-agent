using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #851: two coordinators that share a line (the table, here its in-memory fake) act as one: the limit, the order and each client's share hold across both.</summary>
public sealed class SharedLineTests
{
    private static readonly DateTime T0 = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    private sealed class Pair
    {
        public readonly MemoryRunQueue Queue = new();
        public readonly MemoryRunIndex Index = new();
        public DateTime Now = T0;
        public readonly RunCoordinator A, B;

        public Pair(int max = 2, int perClient = 2, int queuedPerClient = 3, int maxQueued = 100)
        {
            RunCoordinator Make(string name)
            {
                var coordinator = new RunCoordinator(new RunsOptions { MaxConcurrentRuns = max, MaxRunningPerClient = perClient, MaxQueuedPerClient = queuedPerClient, MaxQueuedRuns = maxQueued });
                // No background loop: the tests step the line themselves with PumpOnce.
                coordinator.UseSharedLine(new SharedLine(Queue, Index, name, client => "h:" + client, () => Now, backgroundPump: false));
                return coordinator;
            }
            A = Make("A");
            B = Make("B");
        }
    }

    [Fact]
    public async Task TwoInstancesNeverRunMoreThanTheLimitTogether()
    {
        var pair = new Pair(max: 2, perClient: 2, queuedPerClient: 10);
        var waiting = new List<Task<IDisposable>>();
        foreach (var (coordinator, name) in new[] { (pair.A, "a"), (pair.B, "b") })
        {
            for (int i = 0; i < 4; i++)
            {
                var id = Guid.NewGuid();
                Assert.True(coordinator.TryAdmit(id, name + i).Admitted);
                waiting.Add(coordinator.AcquireSlotAsync(id));
            }
        }

        var holding = new List<IDisposable>();
        var seen = new HashSet<Task<IDisposable>>();
        int finished = 0, worst = 0;
        for (int round = 0; round < 200 && finished < waiting.Count; round++)
        {
            pair.A.PumpOnce();
            pair.B.PumpOnce();
            await Task.Delay(2); // a woken run continues on another thread
            foreach (var task in waiting.Where(t => t.IsCompletedSuccessfully && seen.Add(t))) holding.Add(task.Result);
            worst = Math.Max(worst, pair.Queue.Claimed());
            Assert.True(holding.Count <= 2, $"{holding.Count} runs hold a slot");
            if (round % 3 == 2 && holding.Count > 0) { holding[0].Dispose(); holding.RemoveAt(0); finished++; }
        }

        Assert.Equal(8, finished);
        Assert.True(worst <= 2, $"{worst} slots were used at once");
        Assert.Equal(0, pair.Queue.Claimed());
    }

    [Fact]
    public async Task AFreedSlotGoesToTheNextRunInLineEvenOnTheOtherInstance()
    {
        var pair = new Pair(max: 1);
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        Assert.True(pair.A.TryAdmit(first, "x").Admitted);
        Assert.True(pair.B.TryAdmit(second, "y").Admitted);
        var firstSlot = pair.A.AcquireSlotAsync(first);
        var secondSlot = pair.B.AcquireSlotAsync(second);

        pair.B.PumpOnce();
        Assert.False(secondSlot.IsCompleted); // first is ahead in the line, so B must wait for it
        pair.A.PumpOnce();
        var held = await firstSlot.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(1, pair.B.QueuePosition(second));

        held.Dispose();
        pair.B.PumpOnce();
        (await secondSlot.WaitAsync(TimeSpan.FromSeconds(2))).Dispose();
        Assert.Equal(0, pair.Queue.Claimed() + pair.Queue.Waiting());
    }

    [Fact]
    public void TheLinePlaceAndTheClientShareCountRunsOfBothInstances()
    {
        var pair = new Pair(max: 1, perClient: 1, queuedPerClient: 1);
        Guid a1 = Guid.NewGuid(), b1 = Guid.NewGuid();
        Assert.True(pair.A.TryAdmit(a1, "same").Admitted);
        Assert.True(pair.B.TryAdmit(b1, "other").Admitted);
        _ = pair.A.AcquireSlotAsync(a1);
        _ = pair.B.AcquireSlotAsync(b1);
        Assert.Equal(1, pair.A.QueuePosition(a1));
        Assert.Equal(2, pair.B.QueuePosition(b1)); // behind a run of the other instance

        // "same" may hold one slot and have one more waiting, across both instances.
        Assert.True(pair.B.TryAdmit(Guid.NewGuid(), "same").Admitted);
        var refused = pair.A.TryAdmit(Guid.NewGuid(), "same");
        Assert.False(refused.Admitted);
        Assert.False(refused.Busy);
        Assert.Contains("2 reviews", refused.Refusal);
    }

    [Fact]
    public void AFullLineRefusesWhateverInstanceAsks()
    {
        var pair = new Pair(max: 1, maxQueued: 2);
        Assert.True(pair.A.TryAdmit(Guid.NewGuid(), "a").Admitted);
        Assert.True(pair.B.TryAdmit(Guid.NewGuid(), "b").Admitted);
        var refused = pair.A.TryAdmit(Guid.NewGuid(), "c");
        Assert.False(refused.Admitted);
        Assert.True(refused.Busy);
        Assert.NotNull(refused.RetryAfter);
    }

    [Fact]
    public void AWithdrawnRunLeavesTheLineAndTheIndexOfBothInstances()
    {
        var pair = new Pair();
        var id = Guid.NewGuid();
        pair.A.TryAdmit(id, "x");
        Assert.NotNull(pair.Index.Get(id));
        Assert.Equal(1, pair.Queue.Waiting());

        pair.A.Withdraw(id);
        Assert.Null(pair.Index.Get(id));
        Assert.Equal(0, pair.Queue.Waiting());
        pair.A.Withdraw(id); // twice is safe
    }

    [Fact]
    public void ARunHeldByAnotherInstanceIsActiveUntilItsHeartbeatIsStale()
    {
        var pair = new Pair();
        var id = Guid.NewGuid();
        pair.A.TryAdmit(id, "x");

        Assert.True(pair.B.IsActive(id));
        Assert.False(pair.B.IsActive(Guid.NewGuid()));

        pair.Now = T0.AddSeconds(30);
        pair.Index.Beat("A", pair.Now);
        pair.Now = T0.AddSeconds(33); // past the two seconds B keeps its answer, and A beat 3 seconds ago
        Assert.True(pair.B.IsActive(id));

        pair.Now = T0.AddMinutes(5); // nobody beat since: the holder has stopped answering
        Assert.False(pair.B.IsActive(id));
    }

    [Fact]
    public void ACancelForARunAnotherInstanceHoldsIsLeftInTheIndexForIt()
    {
        var pair = new Pair();
        var id = Guid.NewGuid();
        pair.A.TryAdmit(id, "x");

        Assert.False(pair.A.RequestCancelElsewhere(id, "why")); // held here, so the ordinary cancel applies
        Assert.True(pair.B.RequestCancelElsewhere(id, "why"));
        Assert.Equal("why", pair.Index.Get(id)!.CancelReason);
        Assert.False(pair.B.RequestCancelElsewhere(Guid.NewGuid(), "why")); // nobody holds this run
    }

    [Fact]
    public void WithoutASharedLineNothingChanges()
    {
        var coordinator = new RunCoordinator(1);
        Assert.False(coordinator.IsShared);
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        Assert.True(coordinator.TryAdmit(first, "x").Admitted);
        Assert.True(coordinator.TryAdmit(second, "y").Admitted);
        Assert.Equal(0, coordinator.PumpOnce());
        Assert.Equal(0, coordinator.QueuePosition(first)); // the local line hands the one slot to the first run at once
        Assert.Equal(1, coordinator.QueuePosition(second));
    }
}
