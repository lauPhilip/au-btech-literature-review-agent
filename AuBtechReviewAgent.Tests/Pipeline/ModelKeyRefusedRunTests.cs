using System.Net;
using AuBtechReviewAgent;
using Microsoft.SemanticKernel;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #983: runs 6a2ef2d5, af89469e and cdcc827d had an expired key, every model call was refused, and the page said
/// "The review is complete. The report is ready". A refused key, or a run where every call failed, now ends Failed.
/// </summary>
public class ModelKeyRefusedRunTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "key-refused-" + Guid.NewGuid().ToString("N"));
    private readonly string _metrics = Path.Join(Path.GetTempPath(), "key-refused-metrics-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        TestFolders.TryDelete(_root);
        TestFolders.TryDelete(_metrics);
    }

    private PrismaReviewEngine Engine(FakeChatService chat) => new("test-key", "", null, null, null, new RunsOptions { MaxConcurrentRuns = 1 })
    {
        WorkspaceRoot = _root,
        ChatFactory = _ => chat,
        SourceFactory = _ => new PipelineTests.FakeSource(),
        FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        MetricsStore = new RunMetricsStore(new MetricsOptions { Folder = _metrics }, _metrics),
    };

    private static ReviewRequest Request() => new("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 3, SelectedSources: new[] { "arxiv" });

    [Fact]
    public async Task A401OnTheFirstCallStopsTheRunAtOnceAsFailed()
    {
        var chat = new FakeChatService().RespondsWith(_ => throw new HttpOperationException(HttpStatusCode.Unauthorized,
            "{\"message\":\"Your API key expired on 2026-12-01.\"}", "The model server answered 401: Your API key expired on 2026-12-01.", null));
        var engine = Engine(chat);
        var runId = Guid.NewGuid();

        await Assert.ThrowsAnyAsync<Exception>(() => engine.RunReviewAsync(runId, Request()));

        var state = engine.LoadState(runId)!;
        Assert.Equal(PrismaReviewEngine.StageFailed, state.Stats.ProcessingStage);
        Assert.Equal("The model key was refused: it expired on 2026-12-01. No further model calls were made. Add a valid key and start the review again.",
            state.FailureMessage);
        Assert.Single(chat.Prompts); // one call reached the model, and none after it
        Assert.Equal((1, 1), (state.RunSettings!.LlmCalls, state.RunSettings.LlmFailures));
        Assert.Equal(PrismaReviewEngine.StageFailed, engine.LoadHeader(runId)!.Stage);
        Assert.Empty(engine.MetricsStore.ReadAll());
    }

    [Fact]
    public async Task ARunWhereEveryModelCallFailsEndsFailed()
    {
        var chat = new FakeChatService().RespondsWith(_ => throw new InvalidOperationException("The model answered nothing."));
        var engine = Engine(chat);
        var runId = Guid.NewGuid();

        await Assert.ThrowsAsync<AllModelCallsFailedException>(() => engine.RunReviewAsync(runId, Request()));

        var state = engine.LoadState(runId)!;
        Assert.Equal(PrismaReviewEngine.StageFailed, state.Stats.ProcessingStage);
        int calls = state.RunSettings!.LlmCalls;
        Assert.True(calls > 1, "the run went on after one failed call, as before");
        Assert.Equal(calls, state.RunSettings.LlmFailures);
        Assert.Equal($"Every model call of this run failed ({calls} of {calls}), so it has no report. Try again later, or check the model key.", state.FailureMessage);
        Assert.Empty(engine.MetricsStore.ReadAll());
    }

    [Fact]
    public async Task ARunWithWorkingCallsStillCompletes()
    {
        var engine = Engine(new FakeChatService().RespondsWith(PipelineTests.Respond));
        var runId = Guid.NewGuid();

        await engine.RunReviewAsync(runId, Request());

        Assert.Equal(PrismaReviewEngine.StageComplete, engine.LoadState(runId)!.Stats.ProcessingStage);
        Assert.Single(engine.MetricsStore.ReadAll()); // the store the failed runs leave empty does record a finished one
    }
}
