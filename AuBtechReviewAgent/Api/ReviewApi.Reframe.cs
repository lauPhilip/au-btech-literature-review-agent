using System;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// Answering the pause for too few studies (#1384) through the API: the same engine call as the run page's panel, with
// the edit key that the start returned. Continue goes on with the studies found. A query stops the run as cancelled, and
// the caller starts a new run with that query as searchWords and this run's id as reframesRun, so the new protocol links
// the two. The query is cleaned as the page cleans it and must fit TopicReframe.MaxQueryLength. The engine writes the
// choice, the chosen query and the outcome to reframe.json and the ledger; this method writes nothing of its own.
public sealed partial class ReviewApi
{
    public ApiResult<ReframeAnswered> AnswerReframe(Guid runId, string? editKey, ReframeAnswerBody? body, string baseUrl)
    {
        var header = _engine.LoadHeader(runId);
        if (header == null) return ApiProblems.NoRun();
        if (header.Module != ReviewMethod.SystematicKey) return ApiProblems.NotSystematic();
        if (string.IsNullOrWhiteSpace(editKey)) return ApiProblems.MissingEditKey();
        if (!_engine.CanEdit(runId, editKey)) return ApiProblems.WrongEditKey("answer its pause");

        string? query = TopicReframe.CleanQuery(body?.Query);
        string normalized = ReviewInputGuard.Normalize(body?.Query, singleLine: true).Trim();
        if (body == null || body.Continue == (query != null))
            return ApiProblems.BadReframeAnswer("Send {\"continue\": true} to go on with the studies found, or {\"query\": \"a new search phrase\"} to stop and search again; one of the two.");
        if (normalized.Length > TopicReframe.MaxQueryLength)
            return ApiProblems.BadReframeAnswer($"The query is {normalized.Length} characters; a search phrase has at most {TopicReframe.MaxQueryLength}.");

        if (!_engine.IsAwaitingReframe(runId) || !_engine.SubmitReframe(runId, new ReframeChoice(body.Continue, query), editKey))
        {
            string stage = _engine.LiveStats(runId)?.ProcessingStage ?? _engine.LoadState(runId)?.Stats.ProcessingStage ?? "";
            return ApiProblems.NotAwaitingReframe(stage);
        }
        Log.LogInformation("API run {RunId} answered the reframe pause: {Choice}", runId, body.Continue ? ReframeFile.Continued : ReframeFile.Reframed);
        string next = body.Continue
            ? "The review goes on with the studies it found. Follow its status."
            : $"The review stops as cancelled. Start a new review with \"{query}\" as searchWords and {runId} as reframesRun.";
        return ApiResult<ReframeAnswered>.Ok(new ReframeAnswered(runId, body.Continue ? ReframeFile.Continued : ReframeFile.Reframed,
            query, next, LinksFor(runId, baseUrl)));
    }
}
