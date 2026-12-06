using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The "Runs" settings (appsettings.json) and the coordinator that keeps track of the runs alive in this process. It
// hands out a limited number of slots for the model-heavy phases through one fair line (RunCoordinator.Queue.cs).
// Everything here is in memory: after an app restart no run is active, and PrismaReviewEngine.MarkInterruptedRuns tidies
// up the ledgers that were cut off. With a shared database (RunCoordinator.Shared.cs) the line and the count of slots are
// shared by every instance; Runs:Root then names the same shared folder on each (#851), so a run started on one is read,
// cancelled and downloaded on another. Runs:DemoRunId is a finished run shown as the example report, never deleted, read
// by anyone and changed by no one. A run waits Runs:ScreeningReviewTimeoutHours for the screening review, then goes on
// with the model's decisions.
//
// A cancel asks a live run to stop at its next safe point: a queued run leaves the line at once, a waiting one stops
// waiting, and a running one stops before its next model call or step. It is refused when the run is not alive here,
// was cancelled already, or is past its last safe point (Close). An active run, including one another module's runner
// holds (Hold, the multivocal runner), cannot be deleted, noted or cleaned up; a held run is not a systematic run, so
// ActiveRunIds and Cancel leave it out. The screening review gate is opened before the pause is announced. A
// CancellationTokenSource without a timer holds nothing that needs disposing, so it is simply dropped.
public class RunsOptions
{
    public int MaxConcurrentRuns { get; set; } = 3;

    public int MaxRunningPerClient { get; set; } = 2;

    public int MaxQueuedPerClient { get; set; } = 3;

    public int MaxQueuedRuns { get; set; } = 100;

    public int TypicalRunMinutes { get; set; } = 12;

    public string Root { get; set; } = "";

    public int RetentionDays { get; set; } = 7;

    public int ScreeningReviewTimeoutHours { get; set; } = 24;

    public string DemoRunId { get; set; } = "";
}

public record ScreeningOverride(string PaperId, string Decision, string? Note);

public partial class RunCoordinator
{
    private readonly int _maxConcurrent;
    private readonly RunsOptions _options;
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource<IReadOnlyList<ScreeningOverride>>> _reviewGates = new();
    private readonly ConcurrentDictionary<Guid, DateTime> _active = new();
    private readonly ConcurrentDictionary<Guid, RunStop> _stops = new();
    private readonly ConcurrentDictionary<Guid, DateTime> _held = new();

    public RunCoordinator(int maxConcurrent) : this(new RunsOptions { MaxConcurrentRuns = maxConcurrent }) { }

    public RunCoordinator(RunsOptions options)
    {
        _options = options;
        _maxConcurrent = Math.Max(1, options.MaxConcurrentRuns);
    }

    public int MaxConcurrent => _maxConcurrent;

    public CancellationToken Register(Guid runId)
    {
        _active[runId] = DateTime.UtcNow;
        var stop = new RunStop();
        _stops[runId] = stop;
        return stop.Source.Token;
    }

    public void Unregister(Guid runId)
    {
        _active.TryRemove(runId, out _);
        _reviewGates.TryRemove(runId, out _);
        _stops.TryRemove(runId, out _);
        Withdraw(runId);
    }

    public bool Cancel(Guid runId, string reason)
    {
        if (!_stops.TryGetValue(runId, out var stop)) return false;
        lock (stop)
        {
            if (stop.Closed || stop.Reason != null) return false;
            stop.Reason = reason;
            stop.RequestedUtc = DateTime.UtcNow;
            stop.Source.Cancel();
            return true;
        }
    }

    public (DateTime RequestedUtc, string Reason)? CancelRequest(Guid runId)
    {
        if (!_stops.TryGetValue(runId, out var stop)) return null;
        lock (stop) return stop.Reason == null ? null : (stop.RequestedUtc, stop.Reason);
    }

    public void Close(Guid runId)
    {
        if (!_stops.TryGetValue(runId, out var stop)) return;
        lock (stop) stop.Closed = true;
    }

    public bool IsActive(Guid runId) => _active.ContainsKey(runId) || _held.ContainsKey(runId) || ActiveElsewhere(runId);

    public void Hold(Guid runId) => _held[runId] = DateTime.UtcNow;

    public void Release(Guid runId)
    {
        _held.TryRemove(runId, out _);
        ForgetShared(runId);
    }

    public IReadOnlyCollection<Guid> ActiveRunIds => _active.Keys.ToList();

    public void OpenScreeningReview(Guid runId) =>
        _reviewGates.GetOrAdd(runId, _ => new TaskCompletionSource<IReadOnlyList<ScreeningOverride>>(TaskCreationOptions.RunContinuationsAsynchronously));

    public async Task<IReadOnlyList<ScreeningOverride>?> WaitForScreeningReviewAsync(Guid runId, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        var gate = _reviewGates.GetOrAdd(runId, _ => new TaskCompletionSource<IReadOnlyList<ScreeningOverride>>(TaskCreationOptions.RunContinuationsAsynchronously));
        var finished = await Task.WhenAny(gate.Task, Task.Delay(timeout, cancellationToken)).ConfigureAwait(false);
        _reviewGates.TryRemove(runId, out _);
        if (finished != gate.Task) cancellationToken.ThrowIfCancellationRequested();
        return finished == gate.Task ? gate.Task.Result : null;
    }

    public bool IsAwaitingScreeningReview(Guid runId) => _reviewGates.ContainsKey(runId);

    public bool SubmitScreeningReview(Guid runId, IReadOnlyList<ScreeningOverride> decisions) =>
        _reviewGates.TryGetValue(runId, out var gate) && gate.TrySetResult(decisions);

    private sealed class RunStop
    {
        public CancellationTokenSource Source { get; } = new();
        public string? Reason { get; set; }
        public DateTime RequestedUtc { get; set; }
        public bool Closed { get; set; }
    }
}
