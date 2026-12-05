using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

public sealed partial class MultivocalRunner
{
    /// <summary>
    /// Ends the start when the model refused the key (issue #983). The step ran with its calls refused, so whatever it
    /// decided is not the model's; the stage goes back to where the step began, and a start with a good key runs the
    /// step again. The page says why in plain words.
    /// </summary>
    private async Task StopForRefusedKeyAsync(Guid runId, string stage, string step, ModelKeyRefusedException refused)
    {
        await ResetAsync(runId, stage);
        _log.LogWarning("Multivocal run {RunId} stopped at {Step}: the model key was refused ({Status})", runId, step, (int)refused.Status);
        Set(runId, new MultivocalRunStatus(false, step, null, refused.PlainMessage));
    }
}
