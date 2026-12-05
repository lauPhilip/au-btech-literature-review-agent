using System.Net;
using AuBtechReviewAgent;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The multivocal runner leaves the same traces as a systematic run: the server's memory as each step begins, in
/// progress-step.json (issue #980).
/// </summary>
public class MultivocalRunTraceTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "mlrtrace-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    internal sealed record Kit(RunStore Store, MultivocalRunner Runner, MultivocalScreener Screener, Guid RunId, string Key);

    internal static async Task<Kit> KitAsync(string root, IChatCompletionService chat)
    {
        IChatCompletionService Chat() => LlmRecording.Current ?? chat;
        var store = new RunStore(root);
        var planner = new MultivocalPlanner(store);
        var plan = MultivocalPlan.Example("grey");
        plan.GreySearches = new List<string> { "stackexchange" };
        plan.GreySearchStrings = new List<string> { "context engineering" };
        var (runId, key) = await planner.CreateAsync(plan);
        var searcher = new MultivocalSearcher(store, planner, _ => new ModuleKit.KitGreySource());
        var pages = new MultivocalPages(store, searcher, new PageFetcher(new ModuleKit.KitWeb(), _ => Task.CompletedTask));
        var screener = new MultivocalScreener(store, planner, searcher, Chat, parallelism: 1);
        var assessor = new MultivocalQualityAssessor(store, planner, searcher, screener, pages, Chat, parallelism: 1);
        var mapper = new MultivocalMapper(store, planner, searcher, assessor, Chat);
        var extractor = new MultivocalExtractor(store, planner, searcher, assessor, mapper, pages, Chat, parallelism: 1);
        var synthesiser = new MultivocalSynthesiser(store, planner, searcher, assessor, mapper, extractor, pages, Chat);
        var reporter = new MultivocalReporter(store, planner, searcher, screener, pages, assessor, mapper, extractor, synthesiser);
        var writer = new MultivocalWriter(store, reporter, pages, Chat, "m", parallelism: 1);
        var runner = new MultivocalRunner(store, searcher, screener, assessor, mapper, extractor, synthesiser, pages, writer, () => chat, "m");
        return new Kit(store, runner, screener, runId, key);
    }

    [Fact]
    public async Task EachStepSavesTheServersMemoryAndTheArchiveKeepsIt()
    {
        var kit = await KitAsync(_root, new FakeChatService().RespondsWith(ModuleKit.RespondMultivocal));
        await kit.Runner.RunAsync(kit.RunId, kit.Key);
        Assert.Null(kit.Runner.StatusOf(kit.RunId)?.Error);

        var memory = RunStepFile.LastMemory(kit.Store.FolderOf(kit.RunId));
        Assert.NotNull(memory);
        Assert.Equal("checking", memory!.Step); // the last step of the run, by its progress key
        Assert.True(memory.WorkingSetMb > 0);
        Assert.Contains(RunStepFile.FileName, new MultivocalModule().ArchiveFiles);
    }
}
