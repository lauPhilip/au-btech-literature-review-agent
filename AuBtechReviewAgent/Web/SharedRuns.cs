using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

/// <summary>This process's name in the shared index and line: random on every start, so a restarted instance is a new one and its old runs go stale.</summary>
public sealed record InstanceId(string Value)
{
    public static InstanceId New() => new(Guid.NewGuid().ToString("N"));
}

/// <summary>
/// What an instance does every few seconds while it shares runs (issue #851): says it is alive, passes on cancel requests that
/// another instance left for its runs, clears rows of runs it no longer has, and takes over runs whose instance went silent.
/// A taken-over run ends as "Interrupted", with its ledger and run.json updated, because its model key lived only in the dead
/// instance's memory; its owner starts it again. The slot it held and its place in line are freed at once.
/// </summary>
public sealed class RunHeartbeat(SharedLine line, RunCoordinator coordinator, Func<Guid, string, bool> markInterrupted)
{
    public const string TakeoverMessage = "The server instance running this review stopped answering, so it could not finish. Please start it again.";

    /// <summary>One round. Returns how many runs this instance took over.</summary>
    public int Tick()
    {
        var now = line.Now();
        line.Index.Beat(line.InstanceId, now);

        foreach (var row in line.Index.RunsOf(line.InstanceId))
        {
            if (!coordinator.HoldsLocally(row.Id)) { line.Queue.Remove(row.Id); line.Index.Remove(row.Id); continue; }
            if (row.CancelReason != null) coordinator.Cancel(row.Id, row.CancelReason);
        }

        int taken = 0;
        var before = now - line.StaleAfter;
        foreach (var row in line.Index.Stale(before))
        {
            if (!line.Index.TryTakeOver(row.Id, line.InstanceId, before, now)) continue; // another instance was first
            markInterrupted(row.Id, TakeoverMessage);
            line.Queue.Remove(row.Id);
            line.Index.Remove(row.Id);
            taken++;
            AppLog.For<RunHeartbeat>().LogWarning("Took over run {RunId}: its instance stopped answering. The run is marked interrupted.", row.Id);
        }
        SweepOrphans(before);
        return taken;
    }

    /// <summary>
    /// Takes out the rows of the waiting line whose run has no record in the index: the run is gone, so nothing would ever claim or
    /// clear the row, and it would hold a place or a slot for good. Only rows older than the silence limit are looked at, because a
    /// run's row is written just before its record. The decision is logged with the run's id only (no key, no address, no run data).
    /// </summary>
    private void SweepOrphans(DateTime enqueuedBefore)
    {
        foreach (var id in line.Queue.EnqueuedBefore(enqueuedBefore))
        {
            if (line.Index.Get(id) != null) continue;
            if (line.Queue.Remove(id))
                AppLog.For<RunHeartbeat>().LogWarning("Removed run {RunId} from the waiting line: it has no run record, so nothing would ever clear it.", id);
        }
    }
}

/// <summary>Runs <see cref="RunHeartbeat.Tick"/> on a timer. A round that fails is logged by its error type and tried again at the next beat.</summary>
public sealed class RunHeartbeatWorker(RunHeartbeat heartbeat, TimeSpan interval) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(interval);
        do
        {
            try { heartbeat.Tick(); }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                AppLog.For<RunHeartbeat>().LogWarning("The heartbeat round failed ({Error}); it is tried again.", SharedDatabase.Describe(error));
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken token)
    {
        try { return await timer.WaitForNextTickAsync(token); }
        catch (OperationCanceledException) { return false; }
    }
}

/// <summary>
/// Turns on the shared line when ConnectionStrings:Runs is set: the shared index and queue, the heartbeat worker and the takeover.
/// Settings: Runs:HeartbeatSeconds (default 10), Runs:StaleSeconds (default 60, at least three beats), Runs:PollMilliseconds (default 1000).
/// Nothing set, nothing added: the app keeps its own line, as before.
/// </summary>
public static class SharedRuns
{
    public static IServiceCollection Add(IServiceCollection services, IConfiguration configuration)
    {
        if (SharedDatabase.FromConfiguration(configuration) == null) return services;
        SharedDatabase.Register(services, configuration);
        services.TryAddSingleton(InstanceId.New());
        services.TryAddSingleton<IRunIndex>(sp => new MySqlRunIndex(sp.GetRequiredService<SharedDatabase>()));
        services.TryAddSingleton<IRunQueue>(sp => new MySqlRunQueue(sp.GetRequiredService<SharedDatabase>()));
        services.TryAddSingleton(sp =>
        {
            int beat = Math.Clamp(configuration.GetValue<int?>("Runs:HeartbeatSeconds") ?? 10, 1, 300);
            int stale = Math.Clamp(configuration.GetValue<int?>("Runs:StaleSeconds") ?? 60, beat * 3, 3600);
            int poll = Math.Clamp(configuration.GetValue<int?>("Runs:PollMilliseconds") ?? 1000, 100, 10000);
            var fingerprint = sp.GetService<ApiKeyFingerprint>() ?? new ApiKeyFingerprint(LimitSecret.FromConfiguration(configuration));
            return new SharedLine(sp.GetRequiredService<IRunQueue>(), sp.GetRequiredService<IRunIndex>(), sp.GetRequiredService<InstanceId>().Value,
                client => "client:" + fingerprint.OfAddress(client), poll: TimeSpan.FromMilliseconds(poll), staleAfter: TimeSpan.FromSeconds(stale));
        });
        services.AddHostedService(sp =>
        {
            var engine = sp.GetRequiredService<PrismaReviewEngine>();
            var line = sp.GetRequiredService<SharedLine>();
            int beat = Math.Clamp(configuration.GetValue<int?>("Runs:HeartbeatSeconds") ?? 10, 1, 300);
            return new RunHeartbeatWorker(new RunHeartbeat(line, engine.Coordinator, engine.MarkInterrupted), TimeSpan.FromSeconds(beat));
        });
        return services;
    }

    /// <summary>
    /// Joins the engine's line to the shared one. Call after the app is built and before the restart check, so a run that another instance
    /// holds is not taken for one the restart cut off. Does nothing without a shared database.
    /// </summary>
    public static void Attach(IServiceProvider services, PrismaReviewEngine engine, IConfiguration configuration)
    {
        if (services.GetService<SharedLine>() is not { } line) return;
        engine.Coordinator.UseSharedLine(line);
        if (LimitSecret.FromConfiguration(configuration) == null)
            AppLog.For("Startup").LogWarning("Limits:HmacSecret is not set, so each instance names a client differently and the per-client share of the line is not shared. Set the same secret on every instance.");
    }
}
