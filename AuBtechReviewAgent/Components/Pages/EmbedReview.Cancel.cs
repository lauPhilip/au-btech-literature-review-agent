namespace AuBtechReviewAgent.Components.Pages;

// Stopping the widget's review from the widget (issue #925), with the cancel card of the run page. The edit key never
// leaves this component: EmbedStarter.Cancel hands it to the API's cancel, which checks it again on the server.
public partial class EmbedReview
{
    private bool confirmStop;
    private bool stopRequested;
    private string? stopProblem;
    private string stopReason = "";

    private bool CanStop => runId != Guid.Empty && !string.IsNullOrEmpty(editKey) && !PrismaReviewEngine.IsFinishedStage(stage);

    private void AskToStop()
    {
        confirmStop = true;
        stopProblem = null;
        stopReason = "";
    }

    private void KeepRunning() => confirmStop = false;

    private void SetStopReason(string reason) => stopReason = reason;

    private void Stop()
    {
        confirmStop = false;
        if (!CanStop || stopRequested) return;
        if (Starter.Cancel(runId, editKey, stopReason, Nav.BaseUri.TrimEnd('/'))) stopRequested = true;
        else stopProblem = "The review could not be stopped. It may have just finished.";
        stopReason = "";
    }
}
