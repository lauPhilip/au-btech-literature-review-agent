using System.Net;
using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #851: limits count across instances that share a limit store, keep working when the store fails, and never name an address or a key.</summary>
public sealed class SharedLimitsTests : IDisposable
{
    private static readonly DateTime T0 = new(2026, 12, 2, 10, 0, 30, DateTimeKind.Utc);
    private readonly string _dir = Path.Join(Path.GetTempPath(), "shared-limits-" + Guid.NewGuid().ToString("N"));
    private DateTime _now = T0;

    public void Dispose() => TestFolders.TryDelete(_dir);

    public static IEnumerable<object[]> Stores() => LimitStoreTests.Stores();

    private static ILimitStore Create(string kind) =>
        kind == "mysql" ? new MySqlLimitStore(new SharedDatabase(TestDatabase.ConnectionString!)) : new MemoryLimitStore();

    private sealed class RecordingStore(ILimitStore inner) : ILimitStore
    {
        public readonly List<string> Buckets = new();
        private T Note<T>(string bucket, T value) { lock (Buckets) Buckets.Add(bucket); return value; }
        public int Count(string bucket, DateTime since) => Note(bucket, inner.Count(bucket, since));
        public DateTime? Oldest(string bucket, DateTime since) => Note(bucket, inner.Oldest(bucket, since));
        public void Add(string bucket, DateTime at) { Note(bucket, 0); inner.Add(bucket, at); }
        public bool TryAdd(string bucket, DateTime at, DateTime since, int limit) => Note(bucket, inner.TryAdd(bucket, at, since, limit));
        public bool Remove(string bucket, DateTime at) => Note(bucket, inner.Remove(bucket, at));
        public int Hit(string bucket, DateTime windowStart) => Note(bucket, inner.Hit(bucket, windowStart));
        public void Purge(DateTime before) => inner.Purge(before);
    }

    private sealed class BrokenStore : ILimitStore
    {
        private static InvalidOperationException Down() => new("Server=secret-host;Password=hunter2");
        public int Count(string bucket, DateTime since) => throw Down();
        public DateTime? Oldest(string bucket, DateTime since) => throw Down();
        public void Add(string bucket, DateTime at) => throw Down();
        public bool TryAdd(string bucket, DateTime at, DateTime since, int limit) => throw Down();
        public bool Remove(string bucket, DateTime at) => throw Down();
        public int Hit(string bucket, DateTime windowStart) => throw Down();
        public void Purge(DateTime before) => throw Down();
    }

    private RunQuotaService Instance(string name, ILimitStore store, byte[] secret, QuotaOptions options) =>
        new(options, false, Path.Join(_dir, name), () => _now, secret, store);

    [Theory, MemberData(nameof(Stores))]
    public void TheFreeRunsOfOneAddressAreCountedAcrossTwoInstances(string kind)
    {
        var store = Create(kind);
        byte[] secret = RandomNumberGenerator.GetBytes(32);
        var options = new QuotaOptions { FreeRunsPerDay = 3, GlobalFreeRunsPerDay = 0 };
        var first = Instance("a", store, secret, options);
        var second = Instance("b", store, secret, options);
        string address = "198.51.100." + Random.Shared.Next(1, 250) + "-" + Guid.NewGuid().ToString("N")[..6];

        Assert.True(first.TryReserve(address, QuotaTier.Free, out _, out var lease));
        Assert.True(second.TryReserve(address, QuotaTier.Free, out _, out _));
        Assert.True(first.TryReserve(address, QuotaTier.Free, out _, out _));
        Assert.False(second.TryReserve(address, QuotaTier.Free, out var status, out _));
        Assert.Equal(3, status.Used);

        first.Refund(lease!); // a given-back run is free again on the other instance
        Assert.True(second.TryReserve(address, QuotaTier.Free, out _, out _));
    }

    [Theory, MemberData(nameof(Stores))]
    public void AGivenBackCancelledRunIsGivenBackOncePerDayWhicheverInstanceSettlesIt(string kind)
    {
        var store = Create(kind);
        byte[] secret = RandomNumberGenerator.GetBytes(32);
        var options = new QuotaOptions { FreeRunsPerDay = 5, GlobalFreeRunsPerDay = 0 };
        var first = Instance("a", store, secret, options);
        var second = Instance("b", store, secret, options);

        var one = "g" + Guid.NewGuid().ToString("N")[..8];
        Assert.True(first.TryReserve(one, QuotaTier.Free, out _, out var lease));
        Assert.True(first.RefundCancelled(lease!));
        Assert.True(second.TryReserve(one, QuotaTier.Free, out _, out var again));
        Assert.False(second.RefundCancelled(again!)); // the other instance knows this address had its cancelled run back today
    }

    [Fact]
    public void NoAddressAndNoKeyIsEverNamedInTheStore()
    {
        var store = new RecordingStore(new MemoryLimitStore());
        byte[] secret = RandomNumberGenerator.GetBytes(32);
        var quota = Instance("a", store, secret, new QuotaOptions { FreeRunsPerDay = 3, GlobalFreeRunsPerDay = 50 });
        quota.TryReserve("203.0.113.77", QuotaTier.Free, out _, out _);
        quota.TryReserve("203.0.113.78", QuotaTier.OwnKey, out _, out _);
        var limiter = new SharedWindowLimiter(store, "w60:address:" + new ApiKeyFingerprint(secret).OfAddress("203.0.113.77"), 5, TimeSpan.FromMinutes(1), () => _now);
        limiter.AttemptAcquire();

        Assert.NotEmpty(store.Buckets);
        Assert.All(store.Buckets, b => Assert.DoesNotContain("203.0.113", b));
        Assert.DoesNotContain("global-free", store.Buckets); // the global free-run counter is named by an HMAC too
    }

    [Theory, MemberData(nameof(Stores))]
    public void ACallPerMinuteIsCountedAcrossTwoLimitersAndRefusedWithRetryAfter(string kind)
    {
        var store = Create(kind);
        string bucket = "w60:test:" + Guid.NewGuid().ToString("N")[..12];
        var one = new SharedWindowLimiter(store, bucket, 3, TimeSpan.FromMinutes(1), () => _now);
        var two = new SharedWindowLimiter(store, bucket, 3, TimeSpan.FromMinutes(1), () => _now);

        Assert.True(one.AttemptAcquire().IsAcquired);
        Assert.True(two.AttemptAcquire().IsAcquired);
        Assert.True(one.AttemptAcquire().IsAcquired);
        using var refused = two.AttemptAcquire();
        Assert.False(refused.IsAcquired);
        Assert.True(refused.TryGetMetadata(MetadataName.RetryAfter, out var wait));
        Assert.Equal(TimeSpan.FromSeconds(30), wait);

        _now = T0.AddSeconds(31); // the next minute
        Assert.True(one.AttemptAcquire().IsAcquired);
    }

    [Fact]
    public void WhenTheStoreFailsCallsAreCountedInMemoryAndTheErrorIsNotShown()
    {
        var store = new FallbackLimitStore(new BrokenStore(), new MemoryLimitStore());
        var limiter = new SharedWindowLimiter(store, "w60:down", 2, TimeSpan.FromMinutes(1), () => _now);

        Assert.True(limiter.AttemptAcquire().IsAcquired);
        Assert.True(limiter.AttemptAcquire().IsAcquired);
        Assert.False(limiter.AttemptAcquire().IsAcquired);
        Assert.Equal(0, store.Count("x", T0));
        store.Add("b", T0);
        Assert.Equal(1, store.Count("b", T0.AddMinutes(-1)));
        Assert.True(store.TryAdd("c", T0, T0.AddHours(-1), 1));
        Assert.Null(store.Oldest("zzz", T0));
        Assert.False(store.Remove("zzz", T0));
        store.Purge(T0);
    }

    [Fact]
    public void WithoutADatabaseNoStoreIsRegisteredAndTheFrameworksLimiterIsUsed()
    {
        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        Assert.Null(SharedLimits.Add(services, configuration));
        Assert.Empty(services);
        Assert.Equal("a", SharedLimits.FixedWindow(null, "a", 5, TimeSpan.FromMinutes(1)).PartitionKey);
    }
}
