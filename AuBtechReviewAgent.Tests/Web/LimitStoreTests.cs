using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// What every limit store must do. The in-memory fake always runs these facts; the MySQL store runs them too where
/// TRACEABLE_TEST_MYSQL names a MySQL 8 database (CI has a service container; a workspace without one runs the fake only).
/// </summary>
public sealed class LimitStoreTests
{
    private static readonly DateTime T0 = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    public static IEnumerable<object[]> Stores()
    {
        yield return new object[] { "memory" };
        if (TestDatabase.ConnectionString != null) yield return new object[] { "mysql" };
    }

    // Bucket names are unique per test object, so one database serves every fact.
    private readonly string _prefix = Guid.NewGuid().ToString("N")[..10];
    private string Bucket(string name) => $"t{_prefix}:{name}";

    private static ILimitStore Create(string kind) =>
        kind == "mysql" ? new MySqlLimitStore(new SharedDatabase(TestDatabase.ConnectionString!)) : new MemoryLimitStore();

    [Theory, MemberData(nameof(Stores))]
    public void EventsAfterTheStartAreCounted(string kind)
    {
        var store = Create(kind);
        string b = Bucket("count");
        store.Add(b, T0);
        store.Add(b, T0.AddMinutes(30));
        store.Add(b, T0.AddMinutes(61));

        Assert.Equal(3, store.Count(b, T0.AddMinutes(-1)));
        Assert.Equal(2, store.Count(b, T0));
        Assert.Equal(0, store.Count(b, T0.AddHours(2)));
        Assert.Equal(0, store.Count(Bucket("other"), T0.AddMinutes(-1)));
    }

    [Theory, MemberData(nameof(Stores))]
    public void TheOldestEventInsideTheWindowIsFound(string kind)
    {
        var store = Create(kind);
        string b = Bucket("oldest");
        Assert.Null(store.Oldest(b, T0));
        store.Add(b, T0.AddMinutes(20));
        store.Add(b, T0.AddMinutes(5));
        store.Add(b, T0.AddMinutes(-90));

        Assert.Equal(T0.AddMinutes(5), store.Oldest(b, T0));
        Assert.Null(store.Oldest(b, T0.AddMinutes(30)));
    }

    [Theory, MemberData(nameof(Stores))]
    public void TryAddStopsAtTheLimit(string kind)
    {
        var store = Create(kind);
        string b = Bucket("limit");
        Assert.True(store.TryAdd(b, T0, T0.AddHours(-1), 2));
        Assert.True(store.TryAdd(b, T0.AddMinutes(1), T0.AddHours(-1), 2));
        Assert.False(store.TryAdd(b, T0.AddMinutes(2), T0.AddHours(-1), 2));
        Assert.Equal(2, store.Count(b, T0.AddHours(-1)));
        // An hour on, the first has left the window and a place is free again.
        Assert.True(store.TryAdd(b, T0.AddMinutes(61), T0.AddMinutes(1), 2));
    }

    [Theory, MemberData(nameof(Stores))]
    public void ALimitOfZeroAllowsNothing(string kind)
    {
        var store = Create(kind);
        Assert.False(store.TryAdd(Bucket("zero"), T0, T0.AddHours(-1), 0));
    }

    [Theory, MemberData(nameof(Stores))]
    public void ARefundTakesBackOneEventAtThatTime(string kind)
    {
        var store = Create(kind);
        string b = Bucket("refund");
        store.Add(b, T0);
        store.Add(b, T0);
        Assert.True(store.Remove(b, T0));
        Assert.Equal(1, store.Count(b, T0.AddMinutes(-1)));
        Assert.True(store.Remove(b, T0));
        Assert.False(store.Remove(b, T0));
        Assert.False(store.Remove(Bucket("nothing"), T0));
    }

    [Theory, MemberData(nameof(Stores))]
    public void AFixedWindowCountsHitsAndStartsAgainInTheNextWindow(string kind)
    {
        var store = Create(kind);
        string b = Bucket("window");
        Assert.Equal(1, store.Hit(b, T0));
        Assert.Equal(2, store.Hit(b, T0));
        Assert.Equal(3, store.Hit(b, T0));
        Assert.Equal(1, store.Hit(b, T0.AddMinutes(1)));
        Assert.Equal(2, store.Hit(b, T0.AddMinutes(1)));
        Assert.Equal(1, store.Hit(Bucket("window-other"), T0.AddMinutes(1)));
    }

    [Theory, MemberData(nameof(Stores))]
    public void PurgeForgetsWhatIsOldAndKeepsWhatIsNot(string kind)
    {
        var store = Create(kind);
        string b = Bucket("purge");
        store.Add(b, T0.AddDays(-3));
        store.Add(b, T0);
        store.Hit(b, T0.AddDays(-3));
        store.Purge(T0.AddDays(-2));

        Assert.Equal(1, store.Count(b, T0.AddDays(-5)));
        Assert.Equal(1, store.Hit(b, T0.AddDays(-3))); // the old counter is gone, so this starts at 1
    }

    [Theory, MemberData(nameof(Stores))]
    public async Task ManyCallersNeverGoOverTheLimit(string kind)
    {
        var store = Create(kind);
        string b = Bucket("race");
        int allowed = 0;
        await Task.WhenAll(Enumerable.Range(0, 24).Select(i => Task.Run(() =>
        {
            if (store.TryAdd(b, T0.AddSeconds(i), T0.AddHours(-1), 5)) Interlocked.Increment(ref allowed);
        })));
        Assert.Equal(5, allowed);
        Assert.Equal(5, store.Count(b, T0.AddHours(-1)));
    }
}

/// <summary>The MySQL database the tests may use: TRACEABLE_TEST_MYSQL holds its connection string, set by CI's service container.</summary>
public static class TestDatabase
{
    public const string Variable = "TRACEABLE_TEST_MYSQL";

    public static string? ConnectionString => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)) ? null : Environment.GetEnvironmentVariable(Variable);
}
