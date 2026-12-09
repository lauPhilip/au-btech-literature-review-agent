using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The gate a run waits at when screening left too few studies (TopicReframe, issue #1384). It works like the screening
// review's gate but holds one choice: go on with the studies found, or stop to search again with another phrase. The
// gate is opened before the pause is announced, and a choice is taken only while the gate is open. Waiting ends with
// the choice, with null when the time runs out, or by the run's cancel.
public partial class RunCoordinator
{
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource<ReframeChoice>> _reframeGates = new();

    public void OpenReframe(Guid runId) =>
        _reframeGates.GetOrAdd(runId, _ => new TaskCompletionSource<ReframeChoice>(TaskCreationOptions.RunContinuationsAsynchronously));

    public async Task<ReframeChoice?> WaitForReframeAsync(Guid runId, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        var gate = _reframeGates.GetOrAdd(runId, _ => new TaskCompletionSource<ReframeChoice>(TaskCreationOptions.RunContinuationsAsynchronously));
        try
        {
            var finished = await Task.WhenAny(gate.Task, Task.Delay(timeout, cancellationToken)).ConfigureAwait(false);
            if (finished != gate.Task) cancellationToken.ThrowIfCancellationRequested();
            return finished == gate.Task ? gate.Task.Result : null;
        }
        finally { _reframeGates.TryRemove(runId, out _); }
    }

    public bool IsAwaitingReframe(Guid runId) => _reframeGates.ContainsKey(runId);

    public bool SubmitReframe(Guid runId, ReframeChoice choice) =>
        _reframeGates.TryGetValue(runId, out var gate) && gate.TrySetResult(choice);
}
