using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Several instances that share one limit store start at the same moment: exactly the limit gets in, never one more.</summary>
public sealed class SharedQuotaRaceTests : IDisposable
{
    private readonly string _dir = Path.Join(Path.GetTempPath(), "quota-race-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTime Now = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    public static IEnumerable<object[]> Stores() => LimitStoreTests.Stores();

    public void Dispose() => TestFolders.TryDelete(_dir);

    private static ILimitStore Create(string kind) =>
        kind == "mysql" ? new MySqlLimitStore(new SharedDatabase(TestDatabase.ConnectionString!)) : new MemoryLimitStore();

    private async Task<int> RaceAsync(string kind, QuotaTier tier, QuotaOptions options, int starts)
    {
        var store = Create(kind);
        byte[] secret = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var instances = Enumerable.Range(0, 4).Select(i => new RunQuotaService(options, false, Path.Join(_dir, "i" + i), () => Now, secret, store)).ToArray();
        string address = "10." + Random.Shared.Next(256) + "." + Random.Shared.Next(256) + "." + Random.Shared.Next(256);
        int allowed = 0;
        using var go = new ManualResetEventSlim(false);
        var tasks = Enumerable.Range(0, starts).Select(i => Task.Run(() =>
        {
            go.Wait();
            if (instances[i % instances.Length].TryReserve(address, tier, out _, out _)) Interlocked.Increment(ref allowed);
        })).ToArray();
        go.Set();
        await Task.WhenAll(tasks);
        return allowed;
    }

    [Theory, MemberData(nameof(Stores))]
    public async Task StartsRacingForTheLastFreeRunOfAnAddressTakeExactlyTheLimit(string kind)
    {
        int allowed = await RaceAsync(kind, QuotaTier.Free, new QuotaOptions { FreeRunsPerDay = 3, GlobalFreeRunsPerDay = 0 }, 24);
        Assert.Equal(3, allowed);
    }

    [Theory, MemberData(nameof(Stores))]
    public async Task StartsRacingOnAnOwnKeyTakeExactlyTheHourlyLimit(string kind)
    {
        int allowed = await RaceAsync(kind, QuotaTier.OwnKey, new QuotaOptions { OwnKeyRunsPerHour = 5 }, 24);
        Assert.Equal(5, allowed);
    }

    [Fact]
    public void ARefusedStartForTheGlobalCeilingGivesBackTheAddressRun()
    {
        var store = new MemoryLimitStore();
        var options = new QuotaOptions { FreeRunsPerDay = 3, GlobalFreeRunsPerDay = 1 };
        byte[] secret = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var quota = new RunQuotaService(options, false, _dir, () => Now, secret, store);

        Assert.True(quota.TryReserve("1.1.1.1", QuotaTier.Free, out _, out _));
        Assert.False(quota.TryReserve("2.2.2.2", QuotaTier.Free, out var status, out _));
        Assert.False(status.Allowed);
        Assert.Equal(0, quota.GetStatus("2.2.2.2", QuotaTier.Free).Used);
    }
}
