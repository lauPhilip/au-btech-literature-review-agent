using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The one waiting line for every kind of review (systematic, multivocal, API and MCP). A slot is handed to the first
// run in line whose client holds fewer than Runs:MaxRunningPerClient slots, so one client cannot fill every slot
// while others wait. A new run is admitted (TryAdmit) only while its client has fewer than MaxRunningPerClient +
// MaxQueuedPerClient runs, and while fewer than Runs:MaxQueuedRuns runs wait; beyond that it is refused at once, instead
// of waiting for hours. An admitted run takes its place at once, so a hundred clicks at the same moment are counted one
// by one; Withdraw gives the place, or an unclaimed slot, back and is safe to call twice. The client key is the
// normalised network address; it is held in memory only, while the run lives, and never written or logged.
//
// Enqueue, Dispatch, FreeSlot and WaitFor are called with _gate held; Dispatch counts a slot when it hands it over. With
// a shared line the table hands out the slots instead (PumpOnce), and a released slot is free for every instance at once.
// The wait shown is rounded up, to whole minutes below ten and to five minutes above, so it reads as the guess it is:
// every slot frees about once per typical hold (the average of the last holds, or Runs:TypicalRunMinutes until three
// are timed), so the n-th in line waits about n / slots holds.
public sealed record QueuePlace(int Position, TimeSpan EstimatedWait)
{
    public string Text => $"You are {Ordinal(Position)} in line, {About(EstimatedWait)}.";

    public static string Ordinal(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    public static string About(TimeSpan wait)
    {
        int minutes = Math.Max(1, (int)Math.Ceiling(wait.TotalMinutes));
        if (minutes >= 10) minutes = (int)Math.Ceiling(minutes / 5.0) * 5;
        if (minutes < 60) return $"about {minutes} minute{(minutes == 1 ? "" : "s")}";
        int hours = minutes / 60, rest = minutes % 60;
        return $"about {hours} hour{(hours == 1 ? "" : "s")}{(rest == 0 ? "" : $" {rest} minutes")}";
    }
}

public sealed record RunAdmission(bool Admitted, string? Refusal = null, bool Busy = false, TimeSpan? RetryAfter = null)
{
    public static readonly RunAdmission Ok = new(true);
}

public partial class RunCoordinator
{
    private const int HoldSamples = 20;

    private readonly object _gate = new();
    private int _running;
    private readonly LinkedList<Ticket> _queue = new();
    private readonly Dictionary<Guid, string> _clients = new();
    private readonly Dictionary<Guid, Ticket> _tickets = new();
    private readonly Dictionary<string, int> _runningByClient = new(StringComparer.Ordinal);
    private readonly Queue<TimeSpan> _recentHolds = new();

    public int Running { get { lock (_gate) return _running; } }

    public int Queued { get { lock (_gate) return _queue.Count; } }

    public RunAdmission TryAdmit(Guid runId, string? client)
    {
        if (_shared != null) return TryAdmitShared(runId, client);
        string key = ClientKey(runId, client);
        RunAdmission refusal;
        lock (_gate)
        {
            if (_clients.ContainsKey(runId)) return RunAdmission.Ok;
            int mine = _clients.Values.Count(c => c == key);
            int allowed = _options.MaxRunningPerClient + _options.MaxQueuedPerClient;
            if (mine >= allowed)
            {
                refusal = new RunAdmission(false,
                    $"You already have {mine} reviews running or waiting. Start this one when one of them has finished.");
            }
            else
            {
                _clients[runId] = key;
                var ticket = Enqueue(runId, key);
                Dispatch();
                if (ticket.Granted.Task.IsCompleted || _queue.Count <= _options.MaxQueuedRuns) return RunAdmission.Ok;
                _queue.Remove(ticket.Node);
                _tickets.Remove(runId);
                _clients.Remove(runId);
                var wait = WaitFor(_queue.Count);
                refusal = new RunAdmission(false,
                    $"The tool is busy: {_queue.Count} reviews are waiting already. Try again later, {QueuePlace.About(wait).Replace("about", "in about")}.",
                    Busy: true, RetryAfter: wait);
            }
        }
        AppLog.For<RunCoordinator>().LogInformation("A new run was refused: {Kind}. {Running} running, {Queued} waiting.",
            refusal.Busy ? "the line is full" : "the client has its share", Running, Queued);
        return refusal;
    }

    public void Withdraw(Guid runId)
    {
        ForgetShared(runId);
        lock (_gate)
        {
            _clients.Remove(runId);
            if (!_tickets.Remove(runId, out var ticket)) return;
            if (ticket.Node.List != null)
            {
                _queue.Remove(ticket.Node);
                ticket.Granted.TrySetCanceled();
            }
            else if (ticket.Granted.Task.IsCompletedSuccessfully)
            {
                FreeSlot(ticket);
            }
        }
    }

    public int QueuePosition(Guid runId)
    {
        int local = 0;
        lock (_gate)
        {
            int i = 1;
            foreach (var ticket in _queue)
            {
                if (ticket.RunId == runId) { local = i; break; }
                i++;
            }
        }
        return local == 0 || _shared == null ? local : SharedPosition(runId, local);
    }

    public QueuePlace? PlaceOf(Guid runId)
    {
        int position = QueuePosition(runId);
        if (position == 0) return null;
        lock (_gate) return new QueuePlace(position, WaitFor(position));
    }

    public async Task<IDisposable> AcquireSlotAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        Ticket ticket;
        string? joined = null;
        lock (_gate)
        {
            if (!_tickets.TryGetValue(runId, out ticket!))
            {
                joined = _clients.TryGetValue(runId, out var client) ? client : ClientKey(runId, null);
                ticket = Enqueue(runId, joined);
                Dispatch();
            }
        }
        if (joined != null && _shared != null) JoinShared(runId, joined);

        using (cancellationToken.Register(() =>
        {
            lock (_gate)
            {
                if (ticket.Node.List == null) return;
                _queue.Remove(ticket.Node);
                if (_tickets.TryGetValue(runId, out var current) && current == ticket) _tickets.Remove(runId);
                ticket.Granted.TrySetCanceled();
            }
        }))
        {
            await ticket.Granted.Task.ConfigureAwait(false);
        }
        lock (_gate)
        {
            if (_tickets.TryGetValue(runId, out var current) && current == ticket) _tickets.Remove(runId);
        }
        return new Slot(this, ticket);
    }

    public async Task<IDisposable> AcquireSlotAsync(Guid runId, CancellationToken cancellationToken, Func<QueuePlace, Task> onPlace)
    {
        var acquire = AcquireSlotAsync(runId, cancellationToken);
        QueuePlace? shown = null;
        while (!acquire.IsCompleted)
        {
            if (PlaceOf(runId) is { } place && place != shown)
            {
                shown = place;
                await onPlace(place).ConfigureAwait(false);
            }
            await Task.WhenAny(acquire, Task.Delay(1000, CancellationToken.None)).ConfigureAwait(false);
        }
        return await acquire.ConfigureAwait(false);
    }

    private static string ClientKey(Guid runId, string? client) => string.IsNullOrWhiteSpace(client) ? "run:" + runId.ToString("N") : client;

    private Ticket Enqueue(Guid runId, string client)
    {
        var ticket = new Ticket(runId, client);
        ticket.Node = _queue.AddLast(ticket);
        _tickets[runId] = ticket;
        return ticket;
    }

    private void Dispatch()
    {
        if (_shared != null) return;
        while (_running < _maxConcurrent)
        {
            var node = _queue.First;
            while (node != null && _runningByClient.GetValueOrDefault(node.Value.Client) >= _options.MaxRunningPerClient) node = node.Next;
            if (node == null) return;
            _queue.Remove(node);
            _running++;
            _runningByClient[node.Value.Client] = _runningByClient.GetValueOrDefault(node.Value.Client) + 1;
            node.Value.GrantedUtc = DateTime.UtcNow;
            node.Value.Granted.TrySetResult();
        }
    }

    private void Release(Ticket ticket)
    {
        ForgetShared(ticket.RunId);
        lock (_gate)
        {
            _recentHolds.Enqueue(DateTime.UtcNow - ticket.GrantedUtc);
            while (_recentHolds.Count > HoldSamples) _recentHolds.Dequeue();
            FreeSlot(ticket);
        }
    }

    private void FreeSlot(Ticket ticket)
    {
        _running = Math.Max(0, _running - 1);
        int left = _runningByClient.GetValueOrDefault(ticket.Client) - 1;
        if (left > 0) _runningByClient[ticket.Client] = left; else _runningByClient.Remove(ticket.Client);
        Dispatch();
    }

    private TimeSpan WaitFor(int position)
    {
        var hold = _recentHolds.Count >= 3
            ? TimeSpan.FromTicks((long)_recentHolds.Average(h => h.Ticks))
            : TimeSpan.FromMinutes(Math.Max(1, _options.TypicalRunMinutes));
        return hold * Math.Ceiling(position / (double)_maxConcurrent);
    }

    private sealed class Ticket
    {
        public Ticket(Guid runId, string client)
        {
            RunId = runId;
            Client = client;
        }

        public Guid RunId { get; }
        public string Client { get; }
        public LinkedListNode<Ticket> Node { get; set; } = null!;
        public TaskCompletionSource Granted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public DateTime GrantedUtc { get; set; }
    }

    private sealed class Slot : IDisposable
    {
        private RunCoordinator? _owner;
        private readonly Ticket _ticket;

        public Slot(RunCoordinator owner, Ticket ticket)
        {
            _owner = owner;
            _ticket = ticket;
        }

        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Release(_ticket);
    }
}
