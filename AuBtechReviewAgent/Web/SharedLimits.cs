using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

/// <summary>
/// The limit store with a safety net: when the shared database does not answer, a call is answered from this instance's memory, so a
/// limit still holds per instance and no call fails because of the database. One log line a minute says it happened (never the connection string).
/// </summary>
public sealed class FallbackLimitStore(ILimitStore primary, ILimitStore fallback, Func<DateTime>? utcNow = null) : ILimitStore
{
    private readonly Func<DateTime> _now = utcNow ?? (() => DateTime.UtcNow);
    private DateTime _lastLogged = DateTime.MinValue;

    public int Count(string bucket, DateTime since) => Try(s => s.Count(bucket, since));
    public DateTime? Oldest(string bucket, DateTime since) => Try(s => s.Oldest(bucket, since));
    public void Add(string bucket, DateTime at) => Try(s => { s.Add(bucket, at); return 0; });
    public bool TryAdd(string bucket, DateTime at, DateTime since, int limit) => Try(s => s.TryAdd(bucket, at, since, limit));
    public bool Remove(string bucket, DateTime at) => Try(s => s.Remove(bucket, at));
    public int Hit(string bucket, DateTime windowStart) => Try(s => s.Hit(bucket, windowStart));
    public void Purge(DateTime before) => Try(s => { s.Purge(before); return 0; });

    private T Try<T>(Func<ILimitStore, T> call)
    {
        try { return call(primary); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            var now = _now();
            if (now - _lastLogged > TimeSpan.FromMinutes(1))
            {
                _lastLogged = now;
                AppLog.For<FallbackLimitStore>().LogWarning("The shared limit counters did not answer ({Error}); this instance counts on its own meanwhile.", SharedDatabase.Describe(error));
            }
            return call(fallback);
        }
    }
}

/// <summary>
/// A fixed-window rate limiter whose count lives in the shared limit store, so the limit holds across instances. Windows are aligned to the
/// clock (a minute, an hour), the same on every instance. A call over the limit is refused with the time left in the window as Retry-After.
/// </summary>
public sealed class SharedWindowLimiter(ILimitStore store, string bucket, int limit, TimeSpan window, Func<DateTime>? utcNow = null) : RateLimiter
{
    private readonly Func<DateTime> _now = utcNow ?? (() => DateTime.UtcNow);
    private DateTime _lastUsed = DateTime.UtcNow;

    public override TimeSpan? IdleDuration => DateTime.UtcNow - _lastUsed;
    public override RateLimiterStatistics? GetStatistics() => null;

    protected override RateLimitLease AttemptAcquireCore(int permitCount)
    {
        _lastUsed = DateTime.UtcNow;
        var now = _now();
        var start = new DateTime(now.Ticks - now.Ticks % window.Ticks, DateTimeKind.Utc);
        int count = store.Hit(bucket, start);
        return count <= limit ? Lease.Allowed : new Lease(false, start + window - now);
    }

    protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken) =>
        ValueTask.FromResult(AttemptAcquireCore(permitCount));

    private sealed class Lease(bool acquired, TimeSpan? retryAfter = null) : RateLimitLease
    {
        public static readonly Lease Allowed = new(true);
        public override bool IsAcquired => acquired;
        public override IEnumerable<string> MetadataNames => retryAfter == null ? Array.Empty<string>() : new[] { MetadataName.RetryAfter.Name };

        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            metadata = metadataName == MetadataName.RetryAfter.Name ? retryAfter : null;
            return metadata != null;
        }
    }
}

/// <summary>
/// The shared limit counters (issue #851), on when ConnectionStrings:Runs is set: the quota, the API's per-minute limits and the start limits then
/// count across instances. Nothing set: nothing registered, and each limiter counts in this instance's memory as before.
/// </summary>
public static class SharedLimits
{
    /// <summary>Registers the store and returns it, or returns null when no database is set.</summary>
    public static ILimitStore? Add(IServiceCollection services, IConfiguration configuration)
    {
        if (SharedDatabase.FromConfiguration(configuration) is not { } connection) return null;
        var database = new SharedDatabase(connection);
        services.TryAddSingleton(database);
        var store = new FallbackLimitStore(new MySqlLimitStore(database), new MemoryLimitStore());
        services.TryAddSingleton<ILimitStore>(store);
        return store;
    }

    /// <summary>A limiter for one partition of the API's or the starts' limits: shared when a store is given, else the framework's in-memory window.</summary>
    public static RateLimitPartition<string> FixedWindow(ILimitStore? store, string partition, int limit, TimeSpan window) =>
        store == null
            ? RateLimitPartition.GetFixedWindowLimiter(partition, _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = window, QueueLimit = 0 })
            : RateLimitPartition.Get(partition, key => new SharedWindowLimiter(store, "w" + window.TotalSeconds + ":" + key, limit, window));
}
