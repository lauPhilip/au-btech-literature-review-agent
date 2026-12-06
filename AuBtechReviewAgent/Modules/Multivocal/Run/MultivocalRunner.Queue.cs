using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// A multivocal run waits in the same line as every other review (RunCoordinator) and holds one slot for all its steps.
// While it waits, its status is "Waiting in line" with its place and a rough wait. When the line refuses it, the status
// says why and the run is not started. An admitted run is held as active (RunCoordinator.Hold, also when RunAsync is
// called without Admit) from then until its steps end, so it cannot be deleted, noted or cleaned up while it waits or
// runs. Its owner can leave the line by cancelling it: the run then leaves the line at once and ends as cancelled, as
// it would between two steps; a run that got its slot in the meantime stops before its first step, which is logged at
// debug level. Without a coordinator (the tests that call the runner directly) it starts at once.
public sealed partial class MultivocalRunner
{
    public const string StepWaiting = "Waiting in line";

    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _waits = new();

    public RunCoordinator? Coordinator { get; init; }

    private bool Admit(Guid runId, string? client)
    {
        if (Coordinator == null) return true;
        var admission = Coordinator.TryAdmit(runId, client);
        if (!admission.Admitted)
        {
            Set(runId, new MultivocalRunStatus(false, "Not started", null, admission.Refusal));
            return false;
        }
        Coordinator.Hold(runId);
        return true;
    }

    private async Task RunInLineAsync(Guid runId, string? editKey)
    {
        if (Coordinator == null)
        {
            await RunStepsAsync(runId, editKey);
            return;
        }
        Coordinator.Hold(runId);
        try
        {
            using var slot = await WaitForSlotAsync(Coordinator, runId);
            if (slot != null) await RunStepsAsync(runId, editKey);
        }
        finally
        {
            Coordinator.Withdraw(runId);
            Coordinator.Release(runId);
        }
    }

    private async Task<IDisposable?> WaitForSlotAsync(RunCoordinator coordinator, Guid runId)
    {
        using var wait = new CancellationTokenSource();
        _waits[runId] = wait;
        try
        {
            return await coordinator.AcquireSlotAsync(runId, wait.Token, place =>
            {
                Set(runId, new MultivocalRunStatus(true, StepWaiting, place.Text, null));
                return Task.CompletedTask;
            });
        }
        catch (OperationCanceledException)
        {
            if (!await StoppedAsync(runId)) Set(runId, new MultivocalRunStatus(false, StepWaiting, null, "The run left the line before it started."));
            return null;
        }
        finally
        {
            _waits.TryRemove(runId, out _);
        }
    }

    private void StopWaiting(Guid runId)
    {
        if (!_waits.TryGetValue(runId, out var wait)) return;
        try { wait.Cancel(); }
        catch (ObjectDisposedException) { _log.LogDebug("Run {RunId} got its slot before it left the line; it stops before its first step.", runId); }
    }
}
