using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The line across instances (issue #851). SharedLine is what an instance needs to share it: the shared queue and run
// index, this instance's name, and how clients are named there; a client's address becomes an HMAC before it leaves
// this process. With a SharedLine the slots and the order live in the shared table, so two instances never run more than
// Runs:MaxConcurrentRuns reviews together; this process still holds each of its own runs' tickets and request in memory
// (the model key never leaves it), and claims a slot for one when the table says it is its turn. Without one, nothing
// here runs. A waiting instance asks the table for a slot every Poll; tests turn the background pump off and step the
// line with PumpOnce. An instance silent for longer than StaleAfter counts as dead, with its runs.
//
// A run is known locally before the table has it, so the heartbeat never takes it for a stray row. When the table does
// not answer, no new run is taken in (readiness is false meanwhile), waiting runs keep waiting, and the local place in
// line is shown. A slot claimed for a run withdrawn meanwhile is given back at once, and Grant, called with _gate held,
// counts the slot here as the table does. A cancel for a run another instance holds is left in the shared index, and
// that instance passes it on at its next beat (RunHeartbeat). Whether another instance holds a run is asked at most every
// two seconds.
public sealed class SharedLine(IRunQueue queue, IRunIndex index, string instanceId, Func<string, string> clientHmac,
    Func<DateTime>? utcNow = null, TimeSpan? poll = null, TimeSpan? staleAfter = null, bool backgroundPump = true)
{
    public IRunQueue Queue { get; } = queue;
    public IRunIndex Index { get; } = index;
    public string InstanceId { get; } = instanceId;
    public string ClientHmac(string client) => clientHmac(client);
    public DateTime Now() => (utcNow ?? (() => DateTime.UtcNow))();

    public TimeSpan Poll { get; } = poll ?? TimeSpan.FromSeconds(1);

    public bool BackgroundPump { get; } = backgroundPump;

    public TimeSpan StaleAfter { get; } = staleAfter ?? TimeSpan.FromSeconds(60);
}

public partial class RunCoordinator
{
    private SharedLine? _shared;
    private bool _pumping;
    private IReadOnlySet<Guid> _elsewhere = new HashSet<Guid>();
    private DateTime _elsewhereAt = DateTime.MinValue;

    public bool IsShared => _shared != null;

    public void UseSharedLine(SharedLine line) => _shared = line;

    private RunAdmission TryAdmitShared(Guid runId, string? client)
    {
        var shared = _shared!;
        string key = ClientKey(runId, client);
        lock (_gate)
        {
            if (_clients.ContainsKey(runId)) return RunAdmission.Ok;
            _clients[runId] = key;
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
            if (!wanted) ForgetShared(runId);
            else given++;
        }
    }

    private void Grant(Ticket ticket)
    {
        _queue.Remove(ticket.Node);
        _running++;
        _runningByClient[ticket.Client] = _runningByClient.GetValueOrDefault(ticket.Client) + 1;
        ticket.GrantedUtc = DateTime.UtcNow;
        ticket.Granted.TrySetResult();
    }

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

    private int SharedPosition(Guid runId, int local)
    {
        try { return _shared!.Queue.Position(runId); }
        catch (Exception error) when (error is not OutOfMemoryException) { return local; }
    }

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
