using System;

namespace AuBtechReviewAgent;

// A run whose model cannot be used ends Failed, not Complete (issue #983). Each step of a review catches its own model
// failure and carries on, so a run with an expired key went through every stage and said "The report is ready" over
// a report with nothing in it. The safe points between the stages now also ask the run's recorder about the model: the
// owner's cancel comes first, then a refused key, and at the last safe point before Complete a run whose every model
// call failed has no report. The ledger and the run page say why a run failed in plain words when the model was the cause.
public partial class PrismaReviewEngine
{
    private static void Checkpoint(RunContext ctx)
    {
        ctx.Stop.ThrowIfCancellationRequested();
        if (ctx.Chat.KeyRefused is { } refused) throw new ModelKeyRefusedException(refused.Status, refused.ExpiredOn, refused);
    }

    private static void CheckSomeModelCallWorked(RunContext ctx)
    {
        Checkpoint(ctx);
        if (ctx.Chat.AllCallsFailed) throw new AllModelCallsFailedException(ctx.Chat.Calls.Count);
    }

    private static string FailureText(RunContext ctx, Exception ex) => ex switch
    {
        AllModelCallsFailedException all => all.PlainMessage,
        _ when (ModelKeyRefusedException.From(ex) ?? ctx.Chat.KeyRefused) is { } refused => refused.PlainMessage,
        _ => $"The run stopped with an error: {SanitizeLogMessage(ex.Message)}",
    };
}
