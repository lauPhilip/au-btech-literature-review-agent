using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// What every run queue must do. The in-memory fake always runs these facts; MySQL runs them too where TRACEABLE_TEST_MYSQL names a
/// database. The table is emptied before each MySQL fact, so no other test may use run_queue at the same time (the api collection runs alone).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SharedRunQueueTests
{
    private static readonly DateTime T0 = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    public static IEnumerable<object[]> Stores() => LimitStoreTests.Stores();

    public static IRunQueue Create(string kind)
    {
        if (kind != "mysql") return new MemoryRunQueue();
        var database = new SharedDatabase(TestDatabase.ConnectionString!);
        using (var connection = database.Open())
        using (var clear = SharedDatabase.Command(connection, "DELETE FROM run_queue")) clear.ExecuteNonQuery();
        return new MySqlRunQueue(database);
    }

    private static EnqueueResult Join(IRunQueue queue, Guid id, string client, string instance, int allowed = 5, int maxWaiting = 100) =>
        queue.TryEnqueue(id, client, instance, T0, allowed, maxWaiting);

    [Theory, MemberData(nameof(Stores))]
    public void RunsWaitInTheOrderTheyJoined(string kind)
    {
        var queue = Create(kind);
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        Assert.Equal(EnqueueOutcome.Admitted, Join(queue, a, "x", "i1").Outcome);
        Join(queue, b, "y", "i2");
        Join(queue, c, "x", "i1");

        Assert.Equal((1, 2, 3), (queue.Position(a), queue.Position(b), queue.Position(c)));
        Assert.Equal(3, queue.Waiting());
        Assert.Equal(0, queue.Position(Guid.NewGuid()));
    }

    [Theory, MemberData(nameof(Stores))]
    public void ARunThatJoinsTwiceHasOnePlace(string kind)
    {
        var queue = Create(kind);
        var id = Guid.NewGuid();
        Join(queue, id, "x", "i1");
        var again = Join(queue, id, "x", "i1");

        Assert.Equal(EnqueueOutcome.Admitted, again.Outcome);
        Assert.Equal(1, queue.Waiting());
    }

    [Theory, MemberData(nameof(Stores))]
    public void AClientOverItsShareAndAFullLineAreRefused(string kind)
    {
        var queue = Create(kind);
        Assert.Equal(EnqueueOutcome.Admitted, Join(queue, Guid.NewGuid(), "x", "i1", allowed: 2).Outcome);
        Assert.Equal(EnqueueOutcome.Admitted, Join(queue, Guid.NewGuid(), "x", "i2", allowed: 2).Outcome);
        var refused = Join(queue, Guid.NewGuid(), "x", "i1", allowed: 2);
        Assert.Equal((EnqueueOutcome.ClientFull, 2), (refused.Outcome, refused.ClientRuns));
        Assert.Equal(EnqueueOutcome.Admitted, Join(queue, Guid.NewGuid(), "y", "i1", allowed: 2).Outcome);

        var full = Join(queue, Guid.NewGuid(), "z", "i1", maxWaiting: 3);
        Assert.Equal((EnqueueOutcome.LineFull, 3), (full.Outcome, full.Waiting));
        Assert.Equal(3, queue.Waiting());
    }

    [Theory, MemberData(nameof(Stores))]
    public void AnInstanceClaimsOnlyItsOwnRunsAndOnlyWithinTheFreeSlots(string kind)
    {
        var queue = Create(kind);
        Guid a1 = Guid.NewGuid(), b1 = Guid.NewGuid(), a2 = Guid.NewGuid();
        Join(queue, a1, "x", "A");
        Join(queue, b1, "y", "B");
        Join(queue, a2, "z", "A");

        Assert.Equal(b1, queue.TryClaim("B", 2, 2, T0));
        Assert.Equal(a1, queue.TryClaim("A", 2, 2, T0));
        Assert.Null(queue.TryClaim("A", 2, 2, T0)); // both slots are in use, whoever holds them
        Assert.Equal((2, 1), (queue.Claimed(), queue.Waiting()));

        Assert.True(queue.Remove(a1));
        Assert.False(queue.Remove(a1));
        Assert.Equal(a2, queue.TryClaim("A", 2, 2, T0));
        Assert.Equal(0, queue.Position(a2));
    }

    [Theory, MemberData(nameof(Stores))]
    public void ARunWaitsForAnEarlierRunOfAnotherInstanceWhenOnlyOneSlotIsFree(string kind)
    {
        var queue = Create(kind);
        Guid b1 = Guid.NewGuid(), a1 = Guid.NewGuid();
        Join(queue, b1, "y", "B");
        Join(queue, a1, "x", "A");

        Assert.Null(queue.TryClaim("A", 1, 2, T0)); // b1 is first in line and takes the one slot
        Assert.Equal(b1, queue.TryClaim("B", 1, 2, T0));
        queue.Remove(b1);
        Assert.Equal(a1, queue.TryClaim("A", 1, 2, T0));
    }

    [Theory, MemberData(nameof(Stores))]
    public void AClientNeverHoldsMoreSlotsThanItsShareAndOthersPassIt(string kind)
    {
        var queue = Create(kind);
        Guid x1 = Guid.NewGuid(), x2 = Guid.NewGuid(), y1 = Guid.NewGuid();
        Join(queue, x1, "x", "A");
        Join(queue, x2, "x", "A");
        Join(queue, y1, "y", "A");

        Assert.Equal(x1, queue.TryClaim("A", 3, 1, T0));
        Assert.Equal(y1, queue.TryClaim("A", 3, 1, T0)); // x2 is skipped: x holds its one slot
        Assert.Null(queue.TryClaim("A", 3, 1, T0));
        queue.Remove(x1);
        Assert.Equal(x2, queue.TryClaim("A", 3, 1, T0));
    }

    [Theory, MemberData(nameof(Stores))]
    public async Task TwoInstancesNeverHoldMoreSlotsThanTheLimit(string kind)
    {
        var queue = Create(kind);
        const int max = 3;
        foreach (string instance in new[] { "A", "B" })
            for (int i = 0; i < 10; i++) Join(queue, Guid.NewGuid(), instance + i, instance);
        int worst = 0, claimed = 0;
        await Task.WhenAll(new[] { "A", "B" }.Select(instance => Task.Run(() =>
        {
            for (int i = 0; i < 12; i++)
            {
                if (queue.TryClaim(instance, max, 5, T0) != null) Interlocked.Increment(ref claimed);
                int now = queue.Claimed();
                int seen;
                do { seen = Volatile.Read(ref worst); } while (now > seen && Interlocked.CompareExchange(ref worst, now, seen) != seen);
            }
        })));

        Assert.Equal(max, claimed);
        Assert.Equal(max, queue.Claimed());
        Assert.True(worst <= max, $"{worst} slots were in use at once");
    }
}
