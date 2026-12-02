using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>What every run index must do. The in-memory fake always runs these facts; MySQL runs them too where TRACEABLE_TEST_MYSQL names a database.</summary>
public sealed class SharedRunIndexTests
{
    private static readonly DateTime T0 = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    public static IEnumerable<object[]> Stores() => LimitStoreTests.Stores();

    // Rows of other tests may sit in a shared database, so every fact uses instance names and run ids of its own.
    private readonly string _a = "a-" + Guid.NewGuid().ToString("N")[..12], _b = "b-" + Guid.NewGuid().ToString("N")[..12];

    private static IRunIndex Create(string kind) =>
        kind == "mysql" ? new MySqlRunIndex(new SharedDatabase(TestDatabase.ConnectionString!)) : new MemoryRunIndex();

    [Theory, MemberData(nameof(Stores))]
    public void ARunIsFoundWhereItWasAddedAndKeepsItsStartWhenRefreshed(string kind)
    {
        var index = Create(kind);
        var id = Guid.NewGuid();
        Assert.Null(index.Get(id));
        index.Upsert(id, _a, T0);
        index.Upsert(id, _a, T0.AddSeconds(30));

        var row = index.Get(id)!;
        Assert.Equal(_a, row.InstanceId);
        Assert.Equal(T0, row.Created);
        Assert.Equal(T0.AddSeconds(30), row.Heartbeat);
        Assert.Null(row.CancelReason);
        Assert.Equal(DateTimeKind.Utc, row.Created.Kind);
    }

    [Theory, MemberData(nameof(Stores))]
    public void ARemovedRunIsGoneAndRemovingTwiceSaysSo(string kind)
    {
        var index = Create(kind);
        var id = Guid.NewGuid();
        index.Upsert(id, _a, T0);
        Assert.True(index.Remove(id));
        Assert.False(index.Remove(id));
        Assert.Null(index.Get(id));
    }

    [Theory, MemberData(nameof(Stores))]
    public void ABeatRefreshesOnlyTheRunsOfThatInstance(string kind)
    {
        var index = Create(kind);
        Guid one = Guid.NewGuid(), two = Guid.NewGuid(), other = Guid.NewGuid();
        index.Upsert(one, _a, T0);
        index.Upsert(two, _a, T0);
        index.Upsert(other, _b, T0);

        Assert.Equal(2, index.Beat(_a, T0.AddSeconds(10)));
        Assert.Equal(T0.AddSeconds(10), index.Get(one)!.Heartbeat);
        Assert.Equal(T0, index.Get(other)!.Heartbeat);
        Assert.Equal(0, index.Beat("nobody-" + _a, T0));
    }

    [Theory, MemberData(nameof(Stores))]
    public void ACancelRequestReachesTheInstanceThatHoldsTheRun(string kind)
    {
        var index = Create(kind);
        Guid mine = Guid.NewGuid(), theirs = Guid.NewGuid();
        index.Upsert(mine, _a, T0);
        index.Upsert(theirs, _b, T0);

        Assert.True(index.RequestCancel(mine, "no longer needed"));
        Assert.True(index.RequestCancel(mine, "no longer needed")); // a repeat is still a run that exists
        Assert.False(index.RequestCancel(Guid.NewGuid(), "x"));
        var asked = Assert.Single(index.CancelRequests(_a));
        Assert.Equal((mine, "no longer needed"), (asked.Id, asked.CancelReason));
        Assert.Empty(index.CancelRequests(_b));
    }

    [Theory, MemberData(nameof(Stores))]
    public void RunsAliveElsewhereAndStaleRunsAreTold(string kind)
    {
        var index = Create(kind);
        Guid mine = Guid.NewGuid(), fresh = Guid.NewGuid(), old = Guid.NewGuid();
        index.Upsert(mine, _a, T0);
        index.Upsert(fresh, _b, T0.AddSeconds(50));
        index.Upsert(old, _b, T0.AddSeconds(-100));

        var alive = index.AliveElsewhere(_a, T0.AddSeconds(-60));
        Assert.Contains(fresh, alive);
        Assert.DoesNotContain(old, alive);
        Assert.DoesNotContain(mine, alive);
        var stale = index.Stale(T0.AddSeconds(-60)).Select(r => r.Id).ToList();
        Assert.Contains(old, stale);
        Assert.DoesNotContain(fresh, stale);
    }

    [Theory, MemberData(nameof(Stores))]
    public async Task OnlyOneOfSeveralInstancesTakesOverAStaleRun(string kind)
    {
        var index = Create(kind);
        var id = Guid.NewGuid();
        index.Upsert(id, _b, T0.AddSeconds(-100));
        int winners = 0;
        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() =>
        {
            if (index.TryTakeOver(id, "taker-" + i, T0.AddSeconds(-60), T0)) Interlocked.Increment(ref winners);
        })));

        Assert.Equal(1, winners);
        Assert.StartsWith("taker-", index.Get(id)!.InstanceId);
        Assert.False(index.TryTakeOver(id, _a, T0.AddSeconds(-60), T0), "a run with a fresh heartbeat cannot be taken");
    }
}
