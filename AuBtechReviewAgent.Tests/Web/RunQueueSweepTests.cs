using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>A row in the waiting line whose run has no record is removed by the heartbeat's sweep (MySQL too where TRACEABLE_TEST_MYSQL is set).</summary>
[Collection(ApiCollection.Name)]
public sealed class RunQueueSweepTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    public static IEnumerable<object[]> Stores() => LimitStoreTests.Stores();

    private static (RunHeartbeat Heartbeat, IRunQueue Queue, IRunIndex Index) Create(string kind)
    {
        var queue = SharedRunQueueTests.Create(kind);
        IRunIndex index = new MemoryRunIndex();
        if (kind == "mysql")
        {
            var database = new SharedDatabase(TestDatabase.ConnectionString!);
            using (var connection = database.Open())
            using (var clear = SharedDatabase.Command(connection, "DELETE FROM runs")) clear.ExecuteNonQuery();
            index = new MySqlRunIndex(database);
        }
        var line = new SharedLine(queue, index, "sweeper", c => c, () => Now, staleAfter: TimeSpan.FromSeconds(60), backgroundPump: false);
        return (new RunHeartbeat(line, new RunCoordinator(1), (_, _) => true), queue, index);
    }

    [Theory, MemberData(nameof(Stores))]
    public void ARowWithoutARunRecordIsRemovedAndRowsWithOneStay(string kind)
    {
        var (heartbeat, queue, index) = Create(kind);
        Guid orphanWaiting = Guid.NewGuid(), orphanHolding = Guid.NewGuid(), alive = Guid.NewGuid();
        var old = Now.AddMinutes(-5);
        queue.TryEnqueue(orphanWaiting, "x", "gone", old, 9, 9);
        queue.TryEnqueue(orphanHolding, "y", "gone", old, 9, 9);
        Assert.Equal(orphanWaiting, queue.TryClaim("gone", 1, 1, old));
        queue.TryEnqueue(alive, "z", "other", old, 9, 9);
        index.Upsert(alive, "other", Now);

        heartbeat.Tick();

        Assert.Equal(0, queue.Position(orphanHolding));
        Assert.Equal(0, queue.Claimed());
        Assert.Equal(1, queue.Position(alive));
    }

    [Theory, MemberData(nameof(Stores))]
    public void ARowThatJoinedJustNowIsLeftAloneBecauseItsRecordIsWrittenNext(string kind)
    {
        var (heartbeat, queue, _) = Create(kind);
        var fresh = Guid.NewGuid();
        queue.TryEnqueue(fresh, "x", "other", Now.AddSeconds(-2), 9, 9);

        heartbeat.Tick();

        Assert.Equal(1, queue.Position(fresh));
    }
}
