using AuBtechReviewAgent;
using Microsoft.SemanticKernel.ChatCompletion;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Replaying a run's recorded answers (#1396): a run of the module kit's grey literature review keeps every answer,
/// then runs again from the synthesis with those answers as replay-answers.json.gz. Every prompt is answered from the
/// file, the live model is never asked, and the paper comes out the same. New because the runner had no replay before.
/// </summary>
public class MultivocalReplayTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "mlrreplay-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private static readonly string[] FromSynthesisOn =
    {
        MultivocalSynthesiser.SynthesisFile, GreyReferences.BibFile, GreyReferences.RisFile, GreyReferences.ScreenedFile, MultivocalWriter.PaperFile,
        MultivocalWriter.OutlineFile, MultivocalWriter.PeerReviewFile, MultivocalWriter.AuditFile, PaperSelfCheckFile.FileName,
    };

    private static MultivocalRunner Runner(RunStore store, MultivocalPlanner planner, IChatCompletionService model, out MultivocalWriter writer)
    {
        IChatCompletionService Chat() => LlmRecording.Current ?? model;
        var searcher = new MultivocalSearcher(store, planner, _ => new ModuleKit.KitGreySource());
        var pages = new MultivocalPages(store, searcher, new PageFetcher(new ModuleKit.KitWeb(), _ => Task.CompletedTask));
        var screener = new MultivocalScreener(store, planner, searcher, Chat, parallelism: 1);
        var assessor = new MultivocalQualityAssessor(store, planner, searcher, screener, pages, Chat, parallelism: 1);
        var mapper = new MultivocalMapper(store, planner, searcher, assessor, Chat);
        var extractor = new MultivocalExtractor(store, planner, searcher, assessor, mapper, pages, Chat, parallelism: 1);
        var synthesiser = new MultivocalSynthesiser(store, planner, searcher, assessor, mapper, extractor, pages, Chat);
        var reporter = new MultivocalReporter(store, planner, searcher, screener, pages, assessor, mapper, extractor, synthesiser);
        writer = new MultivocalWriter(store, reporter, pages, Chat, "fake-model", parallelism: 1);
        return new MultivocalRunner(store, searcher, screener, assessor, mapper, extractor, synthesiser, pages, writer, () => model, "fake-model") { KeepAllAnswers = true };
    }

    [Fact]
    public async Task ARunAgainFromTheSynthesisIsAnsweredFromItsRecordedAnswers()
    {
        var store = new RunStore(_root);
        var planner = new MultivocalPlanner(store);
        var plan = MultivocalPlan.Example("grey");
        plan.GreySearches = new List<string> { "stackexchange" };
        plan.GreySearchStrings = new List<string> { "context engineering" };
        var (runId, key) = await planner.CreateAsync(plan);
        var model = new FakeChatService().RespondsWith(ModuleKit.RespondMultivocal);
        await Runner(store, planner, model, out var first).RunAsync(runId, key);
        string folder = store.FolderOf(runId);
        var paper = first.Load(runId)!;
        Assert.Equal(MultivocalWriter.StageChecked, store.LoadHeader(runId)!.Stage);

        File.Copy(Path.Join(folder, LlmAnswerLog.FileName), Path.Join(folder, MultivocalRunner.ReplayFile));
        foreach (string file in FromSynthesisOn) File.Delete(Path.Join(folder, file));
        await RunHeader.WriteAsync(folder, store.LoadHeader(runId)! with { Stage = MultivocalExtractor.StageExtracted });
        var live = new FakeChatService().RespondsWith(_ => throw new InvalidOperationException("The live model was asked."));
        var runner = Runner(store, planner, live, out var second);

        await runner.RunAsync(runId, key);

        Assert.Null(runner.StatusOf(runId)?.Error);
        Assert.Empty(live.Prompts);
        Assert.Equal(MultivocalWriter.StageChecked, store.LoadHeader(runId)!.Stage);
        var again = second.Load(runId)!;
        Assert.Equal(paper.Title, again.Title);
        Assert.Equal(paper.Abstract, again.Abstract);
    }
}
