using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The shared index of live runs (issue #851): the table runs(id, instance_id, created, heartbeat, cancel_reason,
// cancel_requested), and MemoryRunIndex, the fake for tests, which two coordinators in one test can share as they would
// share the table. A row (RunRecord) says which instance holds a live run, when that instance last said it was alive,
// and whether someone asked for the run to be cancelled. A row exists only while the run is queued, running or waiting
// for a screening review, so another instance can answer "is this run alive, and where?", ask it to cancel, and take
// over a run whose instance has stopped answering. Nothing about the person is kept: no key, no address, no e-mail. The
// run itself, its ledger and its files, stays in the run folder (Runs:Root). Times are UTC and come from the caller.
//
// Adding a run that is already there refreshes its heartbeat and keeps its creation time and any cancel request.
// Removing a run that is not there, or asking to cancel a run no instance holds, returns false. The heartbeat marks
// every run this instance holds as alive and returns how many that was. Runs alive elsewhere are those of other
// instances whose heartbeat is after the given time; stale runs, on any instance, have a heartbeat at or before it, and
// taking one over makes this instance its holder for exactly one caller when several try at once.
public sealed record RunRecord(Guid Id, string InstanceId, DateTime Created, DateTime Heartbeat, string? CancelReason);

public interface IRunIndex
{
    void Upsert(Guid id, string instanceId, DateTime now);

    RunRecord? Get(Guid id);

    bool Remove(Guid id);

    int Beat(string instanceId, DateTime now);

    bool RequestCancel(Guid id, string reason);

    IReadOnlyList<RunRecord> RunsOf(string instanceId);

    IReadOnlyList<RunRecord> CancelRequests(string instanceId);

    IReadOnlyList<Guid> AliveElsewhere(string instanceId, DateTime heartbeatAfter);

    IReadOnlyList<RunRecord> Stale(DateTime heartbeatBefore);

    bool TryTakeOver(Guid id, string instanceId, DateTime heartbeatBefore, DateTime now);
}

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
