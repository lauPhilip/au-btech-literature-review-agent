namespace AuBtechReviewAgent;

// The names of the stages of a run. They are written to ReviewStats.ProcessingStage and read by the dashboard, the run
// list and the archive; the multivocal review adds its own stage names. A run in a finished stage does no more work.
// AwaitingReframe is the pause when screening left too few studies (TopicReframe, #1384).
public static class RunStages
{
    public const string StageQueued = "Queued";
    public const string StageScreening = "Screening";
    public const string StageAwaitingReview = "AwaitingScreeningReview";
    public const string StageAwaitingReframe = "AwaitingReframe";
    public const string StageSynthesizing = "Synthesizing";
    public const string StageComplete = "Complete";
    public const string StageFailed = "Failed";
    public const string StageInterrupted = "Interrupted";
    public const string StageCancelled = "Cancelled";

    public static bool IsFinishedStage(string? stage) => stage is StageComplete or StageFailed or StageInterrupted or StageCancelled;
}
