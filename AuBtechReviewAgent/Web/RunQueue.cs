using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The one waiting line and the slots, shared by every instance: the table run_queue(run_id, client_hmac, instance_id,
// enqueued, claimed_by, claimed_at), and MemoryRunQueue, the fake for tests; two coordinators that share one behave as
// two instances that share the table. A row is a run that waits (not claimed) or holds a slot (claimed). The client is
// an HMAC, never an address. Every instance holds only its own runs' requests and keys in memory, so an instance can
// claim only its own rows; the table makes the count of slots in use, the order and each client's share the same for
// all of them.
//
// Enqueue puts the run at the end of the line, unless the client already has the allowed number of runs waiting or
// running or the line is full. It is one call at a time across all instances, so a hundred clicks are counted one by
// one, and a run already in the line is admitted again without a second row. The answer carries the counts the refusal
// messages need: the client's runs waiting or running and the runs waiting, each counting the new one when it was
// admitted. A claim gives a free slot to the first of this instance's runs that is within the free slots, in the order
// of the line, skipping a client that already holds its share of slots; it never lets more than the maximum be claimed
// at once, whichever instance asks, and is null when there is nothing to claim. A place is 1-based among the runs that
// wait, or 0 when the run is not waiting. The sweep asks for rows put in the line at or before a time, waiting or
// holding a slot, to find rows that have no run record. Removing a run takes it out of the line or gives its slot back;
// it is false when the run was not there, and safe to call twice.
public enum EnqueueOutcome { Admitted, ClientFull, LineFull }

public sealed record EnqueueResult(EnqueueOutcome Outcome, int ClientRuns, int Waiting);

public interface IRunQueue
{
    EnqueueResult TryEnqueue(Guid runId, string clientHmac, string instanceId, DateTime now, int clientAllowed, int maxWaiting);

    Guid? TryClaim(string instanceId, int maxConcurrent, int maxPerClient, DateTime now);

    int Position(Guid runId);

    int Waiting();
    int Claimed();

    IReadOnlyList<Guid> EnqueuedBefore(DateTime enqueuedBefore);

    bool Remove(Guid runId);
}

public sealed class MemoryRunQueue : IRunQueue
{
    private sealed record Row(Guid RunId, string Client, string Instance, DateTime Enqueued, long Order, string? ClaimedBy);

    private readonly object _gate = new();
    private readonly List<Row> _rows = new();
    private long _next;

    public EnqueueResult TryEnqueue(Guid runId, string clientHmac, string instanceId, DateTime now, int clientAllowed, int maxWaiting)
    {
        lock (_gate)
        {
            int mine = _rows.Count(r => r.Client == clientHmac), waiting = _rows.Count(r => r.ClaimedBy == null);
            if (_rows.Any(r => r.RunId == runId)) return new EnqueueResult(EnqueueOutcome.Admitted, mine, waiting);
            if (mine >= clientAllowed) return new EnqueueResult(EnqueueOutcome.ClientFull, mine, waiting);
            if (waiting >= maxWaiting) return new EnqueueResult(EnqueueOutcome.LineFull, mine, waiting);
            _rows.Add(new Row(runId, clientHmac, instanceId, now, _next++, null));
            return new EnqueueResult(EnqueueOutcome.Admitted, mine + 1, waiting + 1);
        }
    }

    public Guid? TryClaim(string instanceId, int maxConcurrent, int maxPerClient, DateTime now)
    {
        lock (_gate)
        {
            int free = maxConcurrent - _rows.Count(r => r.ClaimedBy != null);
            if (free <= 0) return null;
            var candidates = _rows.Where(r => r.ClaimedBy == null && _rows.Count(c => c.ClaimedBy != null && c.Client == r.Client) < maxPerClient)
                .OrderBy(r => r.Order).Take(free);
            var mine = candidates.FirstOrDefault(r => r.Instance == instanceId);
            if (mine == null) return null;
            _rows[_rows.IndexOf(mine)] = mine with { ClaimedBy = instanceId };
            return mine.RunId;
        }
    }

    public int Position(Guid runId)
    {
        lock (_gate)
        {
            var waiting = _rows.Where(r => r.ClaimedBy == null).OrderBy(r => r.Order).Select(r => r.RunId).ToList();
            int at = waiting.IndexOf(runId);
            return at < 0 ? 0 : at + 1;
        }
    }

    public int Waiting()
    {
        lock (_gate) return _rows.Count(r => r.ClaimedBy == null);
    }

    public int Claimed()
    {
        lock (_gate) return _rows.Count(r => r.ClaimedBy != null);
    }

    public IReadOnlyList<Guid> EnqueuedBefore(DateTime enqueuedBefore)
    {
        lock (_gate) return _rows.Where(r => r.Enqueued <= enqueuedBefore).OrderBy(r => r.Order).Select(r => r.RunId).ToList();
    }

    public bool Remove(Guid runId)
    {
        lock (_gate) return _rows.RemoveAll(r => r.RunId == runId) > 0;
    }
}
