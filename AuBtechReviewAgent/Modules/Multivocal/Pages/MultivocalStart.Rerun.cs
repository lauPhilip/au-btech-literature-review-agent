using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace AuBtechReviewAgent.Modules.Multivocal.Pages;

// Running the review again from one of its steps, for development only: offered where the multivocal module is a
// preview (Development), to the browser that planned the run, while it is not running. The run is copied by
// MultivocalRunCopy into a new run that starts at the chosen step, the copy's edit key is kept in this browser, and the
// page moves to the copy. The source run stays as it was, so the two papers can be compared.
public partial class MultivocalStart
{
    internal string RerunStep { get; set; } = "";
    internal string? rerunError;
    internal bool copying;

    internal bool CanRunAgain => planned != null && canEdit && ModuleOptions.IsPreview("multivocal") && !Runner.IsRunning(planned.RunId);

    internal IReadOnlyList<MultivocalRestartPoint> RestartPoints => MultivocalRunCopy.PointsFor(stage);

    internal MultivocalRunCopyRecord? CopiedFrom => planned == null ? null : MultivocalRunCopy.Load(Runs.FolderOf(planned.RunId));

    internal async Task RunAgainFromAsync()
    {
        if (!CanRunAgain || copying) return;
        rerunError = null;
        string chosen = RerunStep.Length > 0 ? RerunStep : RestartPoints.LastOrDefault()?.Key ?? "";
        if (!Actions.TryTake(AuBtechReviewAgent.ActionLimiter.StartReview, PrerenderClientAddress ?? "unknown", out string tooMany))
        {
            rerunError = tooMany;
            return;
        }
        copying = true;
        try
        {
            var (copyId, copyKey) = await MultivocalRunCopy.CopyAsync(Runs, planned!.RunId, editKey, chosen);
            try { await JS.InvokeVoidAsync("traceableReview.saveEditKey", copyId.ToString(), copyKey); }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException)
            {
                Logger.LogDebug("Could not keep the edit key in this browser: {Message}", ex.Message);
            }
            Runner.Start(copyId, copyKey, PrerenderClientAddress);
            Nav.NavigateTo($"/mlr/{copyId}");
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException)
        {
            rerunError = ex.Message;
        }
        finally
        {
            copying = false;
        }
    }
}
