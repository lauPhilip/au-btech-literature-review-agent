using System;

namespace AuBtechReviewAgent;

/// <summary>
/// A run whose model cannot be used ends Failed, not Complete (issue #983). Each step of a review catches its own model
/// failure and carries on, so a run with an expired key went through every stage and said "The report is ready" over
/// a report with nothing in it. The safe points between the stages now also ask the run's recorder about the model.
/// </summary>
public partial class PrismaReviewEngine
{
    /// <summary>A safe point between two stages: the owner's cancel first, then a refused key.</summary>
    private static void Checkpoint(RunContext ctx)
    {
        ctx.Stop.ThrowIfCancellationRequested();
        if (ctx.Chat.KeyRefused is { } refused) throw new ModelKeyRefusedException(refused.Status, refused.ExpiredOn, refused);
    }

    /// <summary>The last safe point before Complete: a run whose every model call failed has no report.</summary>
    private static void CheckSomeModelCallWorked(RunContext ctx)
    {
        Checkpoint(ctx);
        if (ctx.Chat.AllCallsFailed) throw new AllModelCallsFailedException(ctx.Chat.Calls.Count);
    }

    /// <summary>What the ledger and the run page say about a failed run, in plain words when the model was the cause.</summary>
    private static string FailureText(RunContext ctx, Exception ex) => ex switch
    {
        AllModelCallsFailedException all => all.PlainMessage,
        _ when (ModelKeyRefusedException.From(ex) ?? ctx.Chat.KeyRefused) is { } refused => refused.PlainMessage,
        _ => $"The run stopped with an error: {SanitizeLogMessage(ex.Message)}",
    };
}
