using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

public enum EnqueueOutcome { Admitted, ClientFull, LineFull }

/// <summary>The answer to a request to join the line: the outcome, and the counts the refusal messages need.</summary>
/// <param name="ClientRuns">How many runs of this client are waiting or running, counting the new one when it was admitted.</param>
/// <param name="Waiting">How many runs wait in the line, counting the new one when it was admitted.</param>
public sealed record EnqueueResult(EnqueueOutcome Outcome, int ClientRuns, int Waiting);

/// <summary>
/// The one waiting line and the slots, shared by every instance: the table run_queue(run_id, client_hmac, instance_id, enqueued,
/// claimed_by, claimed_at). A row is a run that waits (not claimed) or holds a slot (claimed). The client is an HMAC, never an address.
/// Every instance holds only its own runs' requests and keys in memory, so an instance can claim only its own rows; the table
/// makes the count of slots in use, the order and each client's share the same for all of them.
/// </summary>
public interface IRunQueue
{
    /// <summary>
    /// Puts the run at the end of the line, unless the client already has <paramref name="clientAllowed"/> runs waiting or running
    /// or <paramref name="maxWaiting"/> runs wait. One call at a time across all instances, so a hundred clicks are counted one by one.
    /// A run already in the line is admitted again without a second row.
    /// </summary>
    EnqueueResult TryEnqueue(Guid runId, string clientHmac, string instanceId, DateTime now, int clientAllowed, int maxWaiting);

    /// <summary>
    /// Gives a free slot to the first of this instance's runs that is within the free slots, in the order of the line and skipping a
    /// client that holds <paramref name="maxPerClient"/> slots already. Never lets more than <paramref name="maxConcurrent"/> rows be
    /// claimed at once, whichever instance asks. Null when there is nothing to claim now.
    /// </summary>
    Guid? TryClaim(string instanceId, int maxConcurrent, int maxPerClient, DateTime now);

    /// <summary>1-based place among the runs that wait, or 0 when the run is not waiting.</summary>
    int Position(Guid runId);

    /// <summary>Runs that wait, and slots in use.</summary>
    int Waiting();
    int Claimed();

    /// <summary>The runs whose row was put in the line at or before <paramref name="enqueuedBefore"/>, waiting or holding a slot. Used by the sweep for rows that have no run record.</summary>
    IReadOnlyList<Guid> EnqueuedBefore(DateTime enqueuedBefore);

    /// <summary>Takes the run out of the line, or gives its slot back. False when it was not there; safe to call twice.</summary>
    bool Remove(Guid runId);
}

/// <summary>The line in memory: the fake for tests. Two coordinators that share one of these behave as two instances that share the table.</summary>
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
