using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

/// <summary>
/// What an instance needs to share the line with others (issue #851): the shared queue and run index, this instance's name, and
/// how clients are named there. The client's address becomes an HMAC (<see cref="ClientHmac"/>) before it leaves this process.
/// </summary>
public sealed class SharedLine(IRunQueue queue, IRunIndex index, string instanceId, Func<string, string> clientHmac,
    Func<DateTime>? utcNow = null, TimeSpan? poll = null, TimeSpan? staleAfter = null, bool backgroundPump = true)
{
    public IRunQueue Queue { get; } = queue;
    public IRunIndex Index { get; } = index;
    public string InstanceId { get; } = instanceId;
    public string ClientHmac(string client) => clientHmac(client);
    public DateTime Now() => (utcNow ?? (() => DateTime.UtcNow))();

    /// <summary>How often a waiting instance asks the line for a free slot.</summary>
    public TimeSpan Poll { get; } = poll ?? TimeSpan.FromSeconds(1);

    /// <summary>False in tests, which step the line by hand with <see cref="RunCoordinator.PumpOnce"/>.</summary>
    public bool BackgroundPump { get; } = backgroundPump;

    /// <summary>How long an instance may stay silent before its runs count as dead.</summary>
    public TimeSpan StaleAfter { get; } = staleAfter ?? TimeSpan.FromSeconds(60);
}

/// <summary>
/// The line across instances. With a <see cref="SharedLine"/> the slots and the order live in the shared table, so two instances
/// never run more than Runs:MaxConcurrentRuns reviews together; this process still holds each of its own runs' tickets and request in
/// memory (the model key never leaves it), and claims a slot for one when the table says it is its turn. Without one, nothing here runs.
/// </summary>
public partial class RunCoordinator
{
    private SharedLine? _shared;
    private bool _pumping;
    private IReadOnlySet<Guid> _elsewhere = new HashSet<Guid>();
    private DateTime _elsewhereAt = DateTime.MinValue;

    public bool IsShared => _shared != null;

    /// <summary>Turns on the shared line. Call once at start, before any run is admitted.</summary>
    public void UseSharedLine(SharedLine line) => _shared = line;

    private RunAdmission TryAdmitShared(Guid runId, string? client)
    {
        var shared = _shared!;
        string key = ClientKey(runId, client);
        lock (_gate)
        {
            if (_clients.ContainsKey(runId)) return RunAdmission.Ok;
            _clients[runId] = key; // known here before the table has it, so the heartbeat never takes it for a stray row
        }
        EnqueueResult result;
        try
        {
            result = shared.Queue.TryEnqueue(runId, shared.ClientHmac(key), shared.InstanceId, shared.Now(),
                _options.MaxRunningPerClient + _options.MaxQueuedPerClient, _options.MaxQueuedRuns);
            if (result.Outcome == EnqueueOutcome.Admitted) shared.Index.Upsert(runId, shared.InstanceId, shared.Now());
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            lock (_gate) _clients.Remove(runId);
            // Without the shared line no run can be given a slot, so none is taken in; readiness is false meanwhile.
            AppLog.For<RunCoordinator>().LogError("The shared line did not answer ({Error}); a new run was refused.", SharedDatabase.Describe(error));
            return new RunAdmission(false, "The tool is busy. Try again in a minute.", Busy: true, RetryAfter: TimeSpan.FromMinutes(1));
        }

        if (result.Outcome != EnqueueOutcome.Admitted) lock (_gate) _clients.Remove(runId);
        if (result.Outcome == EnqueueOutcome.ClientFull)
            return new RunAdmission(false, $"You already have {result.ClientRuns} reviews running or waiting. Start this one when one of them has finished.");
        if (result.Outcome == EnqueueOutcome.LineFull)
        {
            var wait = TimeSpan.FromMinutes(Math.Max(1, _options.TypicalRunMinutes)) * Math.Ceiling(result.Waiting / (double)_maxConcurrent);
            return new RunAdmission(false,
                $"The tool is busy: {result.Waiting} reviews are waiting already. Try again later, {QueuePlace.About(wait).Replace("about", "in about")}.", Busy: true, RetryAfter: wait);
        }
        lock (_gate) Enqueue(runId, key);
        EnsurePump();
        return RunAdmission.Ok;
    }

    /// <summary>A run that reached AcquireSlotAsync without being admitted still needs its row in the shared line.</summary>
    private void JoinShared(Guid runId, string client)
    {
        var shared = _shared!;
        try
        {
            shared.Queue.TryEnqueue(runId, shared.ClientHmac(client), shared.InstanceId, shared.Now(), int.MaxValue, int.MaxValue);
            shared.Index.Upsert(runId, shared.InstanceId, shared.Now());
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            AppLog.For<RunCoordinator>().LogError("The shared line did not answer ({Error}); a run keeps waiting.", SharedDatabase.Describe(error));
        }
        EnsurePump();
    }

    /// <summary>Takes the run's row out of the shared line and index. Safe to call twice, and never throws.</summary>
    private void ForgetShared(Guid runId)
    {
        if (_shared is not { } shared) return;
        try
        {
            shared.Queue.Remove(runId);
            shared.Index.Remove(runId);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            AppLog.For<RunCoordinator>().LogWarning("Could not take a run out of the shared line ({Error}); its instance's silence will clear it.", SharedDatabase.Describe(error));
        }
    }

    /// <summary>
    /// Asks the shared line for slots for this instance's waiting runs and wakes the ones it gets. Returns how many were given.
    /// The background loop calls this; a test calls it to step the line by hand.
    /// </summary>
    public int PumpOnce()
    {
        if (_shared is not { } shared) return 0;
        int given = 0;
        while (true)
        {
            lock (_gate)
            {
                if (_queue.Count == 0) return given;
            }
            Guid? claimed;
            try { claimed = shared.Queue.TryClaim(shared.InstanceId, _maxConcurrent, _options.MaxRunningPerClient, shared.Now()); }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                AppLog.For<RunCoordinator>().LogWarning("The shared line did not answer ({Error}); waiting runs keep waiting.", SharedDatabase.Describe(error));
                return given;
            }
            if (claimed is not { } runId) return given;

            bool wanted;
            lock (_gate)
            {
                wanted = _tickets.TryGetValue(runId, out var ticket) && ticket.Node.List != null;
                if (wanted) Grant(ticket!);
            }
            if (!wanted) ForgetShared(runId); // withdrawn while the claim was on its way: give the slot back at once
            else given++;
        }
    }

    // Called under _gate: the slot is counted here and in the table.
    private void Grant(Ticket ticket)
    {
        _queue.Remove(ticket.Node);
        _running++;
        _runningByClient[ticket.Client] = _runningByClient.GetValueOrDefault(ticket.Client) + 1;
        ticket.GrantedUtc = DateTime.UtcNow;
        ticket.Granted.TrySetResult();
    }

    /// <summary>Whether this process knows the run: it is registered, held, or has a place in the line here.</summary>
    public bool HoldsLocally(Guid runId)
    {
        lock (_gate) return _active.ContainsKey(runId) || _held.ContainsKey(runId) || _tickets.ContainsKey(runId) || _clients.ContainsKey(runId);
    }

    private void EnsurePump()
    {
        if (_shared is not { BackgroundPump: true }) return;
        lock (_gate)
        {
            if (_pumping) return;
            _pumping = true;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    PumpOnce();
                    lock (_gate)
                    {
                        if (_queue.Count == 0) { _pumping = false; return; }
                    }
                    await Task.Delay(_shared!.Poll).ConfigureAwait(false);
                }
            }
            catch
            {
                lock (_gate) _pumping = false;
            }
        });
    }

    /// <summary>The place in the shared line, or the local one when the table does not answer.</summary>
    private int SharedPosition(Guid runId, int local)
    {
        try { return _shared!.Queue.Position(runId); }
        catch (Exception error) when (error is not OutOfMemoryException) { return local; }
    }

    /// <summary>
    /// Leaves a cancel request for the instance that holds the run, which passes it on at its next beat (RunHeartbeat). True when another
    /// instance holds the run and the request was left; false when none does, so the caller can say the run is not cancellable.
    /// </summary>
    public bool RequestCancelElsewhere(Guid runId, string reason)
    {
        if (_shared is not { } shared || HoldsLocally(runId) || !ActiveElsewhere(runId)) return false;
        try { return shared.Index.RequestCancel(runId, reason); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            AppLog.For<RunCoordinator>().LogWarning("Could not leave a cancel request ({Error}).", SharedDatabase.Describe(error));
            return false;
        }
    }

    /// <summary>True while another instance, with a heartbeat, holds this run. Asked at most every two seconds.</summary>
    private bool ActiveElsewhere(Guid runId)
    {
        if (_shared is not { } shared) return false;
        var now = shared.Now();
        lock (_gate)
        {
            if (now - _elsewhereAt < TimeSpan.FromSeconds(2)) return _elsewhere.Contains(runId);
        }
        try
        {
            var alive = shared.Index.AliveElsewhere(shared.InstanceId, now - shared.StaleAfter).ToHashSet();
            lock (_gate) { _elsewhere = alive; _elsewhereAt = now; }
            return alive.Contains(runId);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            AppLog.For<RunCoordinator>().LogWarning("Could not ask the shared index ({Error}).", SharedDatabase.Describe(error));
            return false;
        }
    }
}
