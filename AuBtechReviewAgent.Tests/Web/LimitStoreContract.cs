using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>What every limit store must do. The in-memory fake and the MySQL store run the same facts, so the fake stands for the real one.</summary>
public abstract class LimitStoreContract
{
    protected static readonly DateTime T0 = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    /// <summary>A store with nothing in it. Bucket names are made unique by <see cref="Bucket"/>, so one database can serve many facts.</summary>
    protected abstract ILimitStore Create();

    private readonly string _prefix = Guid.NewGuid().ToString("N")[..10];
    protected string Bucket(string name) => $"t{_prefix}:{name}";

    [Fact]
    public void EventsAfterTheStartAreCounted()
    {
        var store = Create();
        string b = Bucket("count");
        store.Add(b, T0);
        store.Add(b, T0.AddMinutes(30));
        store.Add(b, T0.AddMinutes(61));

        Assert.Equal(3, store.Count(b, T0.AddMinutes(-1)));
        Assert.Equal(2, store.Count(b, T0));
        Assert.Equal(0, store.Count(b, T0.AddHours(2)));
        Assert.Equal(0, store.Count(Bucket("other"), T0.AddMinutes(-1)));
    }

    [Fact]
    public void TheOldestEventInsideTheWindowIsFound()
    {
        var store = Create();
        string b = Bucket("oldest");
        Assert.Null(store.Oldest(b, T0));
        store.Add(b, T0.AddMinutes(20));
        store.Add(b, T0.AddMinutes(5));
        store.Add(b, T0.AddMinutes(-90));

        Assert.Equal(T0.AddMinutes(5), store.Oldest(b, T0));
        Assert.Null(store.Oldest(b, T0.AddMinutes(30)));
    }

    [Fact]
    public void TryAddStopsAtTheLimit()
    {
        var store = Create();
        string b = Bucket("limit");
        Assert.True(store.TryAdd(b, T0, T0.AddHours(-1), 2));
        Assert.True(store.TryAdd(b, T0.AddMinutes(1), T0.AddHours(-1), 2));
        Assert.False(store.TryAdd(b, T0.AddMinutes(2), T0.AddHours(-1), 2));
        Assert.Equal(2, store.Count(b, T0.AddHours(-1)));
        // An hour on, the first has left the window and a place is free again.
        Assert.True(store.TryAdd(b, T0.AddMinutes(61), T0.AddMinutes(1), 2));
    }

    [Fact]
    public void ALimitOfZeroAllowsNothing()
    {
        var store = Create();
        Assert.False(store.TryAdd(Bucket("zero"), T0, T0.AddHours(-1), 0));
    }

    [Fact]
    public void ARefundTakesBackOneEventAtThatTime()
    {
        var store = Create();
        string b = Bucket("refund");
        store.Add(b, T0);
        store.Add(b, T0);
        Assert.True(store.Remove(b, T0));
        Assert.Equal(1, store.Count(b, T0.AddMinutes(-1)));
        Assert.True(store.Remove(b, T0));
        Assert.False(store.Remove(b, T0));
        Assert.False(store.Remove(Bucket("nothing"), T0));
    }

    [Fact]
    public void AFixedWindowCountsHitsAndStartsAgainInTheNextWindow()
    {
        var store = Create();
        string b = Bucket("window");
        Assert.Equal(1, store.Hit(b, T0));
        Assert.Equal(2, store.Hit(b, T0));
        Assert.Equal(3, store.Hit(b, T0));
        Assert.Equal(1, store.Hit(b, T0.AddMinutes(1)));
        Assert.Equal(2, store.Hit(b, T0.AddMinutes(1)));
        Assert.Equal(1, store.Hit(Bucket("window-other"), T0.AddMinutes(1)));
    }

    [Fact]
    public void PurgeForgetsWhatIsOldAndKeepsWhatIsNot()
    {
        var store = Create();
        string b = Bucket("purge");
        store.Add(b, T0.AddDays(-3));
        store.Add(b, T0);
        store.Hit(b, T0.AddDays(-3));
        store.Purge(T0.AddDays(-2));

        Assert.Equal(1, store.Count(b, T0.AddDays(-5)));
        Assert.Equal(1, store.Hit(b, T0.AddDays(-3))); // the old counter is gone, so this starts at 1
    }

    [Fact]
    public async Task ManyCallersNeverGoOverTheLimit()
    {
        var store = Create();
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
