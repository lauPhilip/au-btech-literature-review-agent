using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

/// <summary>
/// One live run in the shared index: which instance holds it, when that instance last said it was alive, and whether someone
/// asked for the run to be cancelled. Nothing about the person is kept: no key, no address, no e-mail. The run itself, its ledger and
/// its files, stays in the run folder (Runs:Root); the index only says where a live run is.
/// </summary>
public sealed record RunRecord(Guid Id, string InstanceId, DateTime Created, DateTime Heartbeat, string? CancelReason);

/// <summary>
/// The table runs(id, instance_id, created, heartbeat, cancel_reason, cancel_requested). A row exists only while the run is
/// queued, running or waiting for a screening review, so another instance can answer "is this run alive, and where?", ask it to
/// cancel, and take over a run whose instance has stopped answering. Times are UTC and come from the caller.
/// </summary>
public interface IRunIndex
{
    /// <summary>Adds the run for this instance, or refreshes its heartbeat; the creation time and a cancel request are kept.</summary>
    void Upsert(Guid id, string instanceId, DateTime now);

    RunRecord? Get(Guid id);

    /// <summary>Takes the run out of the index (it ended or was withdrawn). False when it was not there.</summary>
    bool Remove(Guid id);

    /// <summary>Says that this instance is alive: the heartbeat of every run it holds. Returns how many runs that was.</summary>
    int Beat(string instanceId, DateTime now);

    /// <summary>Asks the instance that holds the run to cancel it. False when no instance holds the run.</summary>
    bool RequestCancel(Guid id, string reason);

    /// <summary>Every run this instance holds.</summary>
    IReadOnlyList<RunRecord> RunsOf(string instanceId);

    /// <summary>The runs of this instance that someone asked to cancel.</summary>
    IReadOnlyList<RunRecord> CancelRequests(string instanceId);

    /// <summary>The ids of runs held by other instances whose heartbeat is after <paramref name="heartbeatAfter"/>: runs that are alive elsewhere.</summary>
    IReadOnlyList<Guid> AliveElsewhere(string instanceId, DateTime heartbeatAfter);

    /// <summary>Runs, on any instance, whose heartbeat is at or before <paramref name="heartbeatBefore"/>: their instance has stopped answering.</summary>
    IReadOnlyList<RunRecord> Stale(DateTime heartbeatBefore);

    /// <summary>Makes this instance the holder of a stale run; true for exactly one caller when several try at once.</summary>
    bool TryTakeOver(Guid id, string instanceId, DateTime heartbeatBefore, DateTime now);
}

/// <summary>The run index in memory: the fake for tests, which two coordinators in one test can share as they would share the table.</summary>
public sealed class MemoryRunIndex : IRunIndex
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, RunRecord> _rows = new();

    public void Upsert(Guid id, string instanceId, DateTime now)
    {
        lock (_gate)
            _rows[id] = _rows.TryGetValue(id, out var old) ? old with { InstanceId = instanceId, Heartbeat = now } : new RunRecord(id, instanceId, now, now, null);
    }

    public RunRecord? Get(Guid id)
    {
        lock (_gate) return _rows.GetValueOrDefault(id);
    }

    public bool Remove(Guid id)
    {
        lock (_gate) return _rows.Remove(id);
    }

    public int Beat(string instanceId, DateTime now)
    {
        lock (_gate)
        {
            var mine = _rows.Values.Where(r => r.InstanceId == instanceId).ToList();
            foreach (var row in mine) _rows[row.Id] = row with { Heartbeat = now };
            return mine.Count;
        }
    }

    public bool RequestCancel(Guid id, string reason)
    {
        lock (_gate)
        {
            if (!_rows.TryGetValue(id, out var row)) return false;
            _rows[id] = row with { CancelReason = reason };
            return true;
        }
    }

    public IReadOnlyList<RunRecord> RunsOf(string instanceId)
    {
        lock (_gate) return _rows.Values.Where(r => r.InstanceId == instanceId).ToList();
    }

    public IReadOnlyList<RunRecord> CancelRequests(string instanceId)
    {
        lock (_gate) return _rows.Values.Where(r => r.InstanceId == instanceId && r.CancelReason != null).ToList();
    }

    public IReadOnlyList<Guid> AliveElsewhere(string instanceId, DateTime heartbeatAfter)
    {
        lock (_gate) return _rows.Values.Where(r => r.InstanceId != instanceId && r.Heartbeat > heartbeatAfter).Select(r => r.Id).ToList();
    }

    public IReadOnlyList<RunRecord> Stale(DateTime heartbeatBefore)
    {
        lock (_gate) return _rows.Values.Where(r => r.Heartbeat <= heartbeatBefore).ToList();
    }

    public bool TryTakeOver(Guid id, string instanceId, DateTime heartbeatBefore, DateTime now)
    {
        lock (_gate)
        {
            if (!_rows.TryGetValue(id, out var row) || row.Heartbeat > heartbeatBefore) return false;
            _rows[id] = row with { InstanceId = instanceId, Heartbeat = now };
            return true;
        }
    }
}
