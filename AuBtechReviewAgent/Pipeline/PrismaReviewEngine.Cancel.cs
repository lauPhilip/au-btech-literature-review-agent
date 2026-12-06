using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// Cancelling a run (issue #233). The owner of a run, the holder of its edit key, may stop it. A queued run leaves
// the line, a run waiting for the human screening check stops waiting, and a running one stops at its next safe
// point: before its next model call or its next step. The run ends in the stage "Cancelled", with the time and the
// reason in its ledger and in run.json, and its folder is kept until the normal clean-up. CancelRun is the one way to
// cancel, for the page and the API: it is true when a live run was asked to stop, and false when the key does not fit or
// the run is finished, unknown or cancelled already. A run another instance holds (#851) gets the request through the
// shared index at its next beat, and another module's runs (the grey literature runner) through a canceller it added.
// The reason is kept as one line of plain text of at most 300 characters. RunCancelledException is thrown only for a
// run its owner cancelled, so a caller can tell it from a failure (a timeout is an OperationCanceledException too).
public partial class PrismaReviewEngine
{
    public const int MaxCancelReasonLength = 300;

    public const string NoCancelReason = "No reason was given.";

    private readonly List<Func<Guid, string?, string, bool>> _otherCancellers = new();

    public void AddCanceller(Func<Guid, string?, string, bool> cancel)
    {
        lock (_otherCancellers) _otherCancellers.Add(cancel);
    }

    public bool CancelRun(Guid runId, string? editKey, string? reason)
    {
        if (!CanEdit(runId, editKey)) return false;
        string clean = CleanCancelReason(reason);
        if (Coordinator.Cancel(runId, clean))
        {
            _log.LogInformation("Run {RunId}: its owner asked to cancel it.", runId);
            return true;
        }
        if (Coordinator.RequestCancelElsewhere(runId, clean))
        {
            _log.LogInformation("Run {RunId}: its owner asked to cancel it; another instance holds it.", runId);
            return true;
        }
        List<Func<Guid, string?, string, bool>> others;
        lock (_otherCancellers) others = _otherCancellers.ToList();
        return others.Any(cancel => cancel(runId, editKey, clean));
    }

    public static string CleanCancelReason(string? reason)
    {
        string clean = ReviewInputGuard.Normalize(reason, singleLine: true).Trim();
        if (clean.Length > MaxCancelReasonLength) clean = clean[..MaxCancelReasonLength].TrimEnd();
        return clean.Length == 0 ? NoCancelReason : clean;
    }

    private async Task EndCancelledAsync(RunContext ctx)
    {
        var request = Coordinator.CancelRequest(ctx.RunId);
        _log.LogInformation("Run {RunId} was cancelled during {Stage}.", ctx.RunId, ctx.State.Stats.ProcessingStage);
        ctx.State.Stats.ProcessingStage = RunStages.StageCancelled;
        ctx.State.Stats.QueuePosition = 0;
        ctx.State.CancelledUtc = request?.RequestedUtc ?? DateTime.UtcNow;
        ctx.State.CancelReason = request?.Reason ?? NoCancelReason;
        ctx.State.FailureMessage = $"The run was cancelled by the person who started it. Reason: {ctx.State.CancelReason}";
        ctx.State.CompletedUtc = DateTime.UtcNow;
        try { await PublishAsync(ctx); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log.LogWarning("Could not save the ledger of the cancelled run: {Message}", SanitizeLogMessage(ex.Message));
        }
    }
}

public sealed class RunCancelledException : OperationCanceledException
{
    public RunCancelledException(Exception inner, CancellationToken token)
        : base("The run was cancelled by the person who started it.", inner, token) { }
}
