using AuBtechReviewAgent;
using Microsoft.SemanticKernel.ChatCompletion;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>A whole grey literature run with Llm:SecondScreenerModel (#792): the second screening goes to its own model and the run's texts name it.</summary>
public class MultivocalSecondScreenerRunnerTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "mlrsecrun-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    [Fact]
    public async Task TheSecondScreeningGoesToItsOwnModelAndEveryTextSaysSo()
    {
        var options = new LlmOptions { Model = "large-model", FastModel = "small-model", SecondScreenerModel = "other-model" };
        var (main, fast, second) = (new FakeChatService().RespondsWith(ModuleKit.RespondMultivocal), new FakeChatService().RespondsWith(ModuleKit.RespondMultivocal), new FakeChatService().RespondsWith(ModuleKit.RespondMultivocal));
        var routed = new StageRoutedChatService(main, options, ("small-model", fast), ("other-model", second));
        IChatCompletionService Chat() => LlmRecording.Current ?? (IChatCompletionService)routed;

        var store = new RunStore(_root);
        var planner = new MultivocalPlanner(store) { ScreeningModel = options.ModelFor("screening"), SecondScreenerModel = options.SecondScreenerModel };
        var plan = MultivocalPlan.Example("grey");
        plan.GreySearches = new List<string> { "stackexchange" };
        plan.GreySearchStrings = new List<string> { "context engineering" };
        var (runId, key) = await planner.CreateAsync(plan);
        var searcher = new MultivocalSearcher(store, planner, _ => new ModuleKit.KitGreySource());
        var pages = new MultivocalPages(store, searcher, new PageFetcher(new ModuleKit.KitWeb(), _ => Task.CompletedTask));
        var screener = new MultivocalScreener(store, planner, searcher, Chat, model: options.ModelFor("screening"), parallelism: 1, modelFor: options.ModelFor);
        var assessor = new MultivocalQualityAssessor(store, planner, searcher, screener, pages, Chat, parallelism: 1);
        var mapper = new MultivocalMapper(store, planner, searcher, assessor, Chat);
        var extractor = new MultivocalExtractor(store, planner, searcher, assessor, mapper, pages, Chat, parallelism: 1);
        var synthesiser = new MultivocalSynthesiser(store, planner, searcher, assessor, mapper, extractor, pages, Chat);
        var reporter = new MultivocalReporter(store, planner, searcher, screener, pages, assessor, mapper, extractor, synthesiser);
        var writer = new MultivocalWriter(store, reporter, pages, Chat, options.Model, parallelism: 1, checkModel: options.ModelFor("citation-check"));
        var runner = new MultivocalRunner(store, searcher, screener, assessor, mapper, extractor, synthesiser, pages, writer, () => routed, options.Model);

        await runner.RunAsync(runId, key);
        Assert.Null(runner.StatusOf(runId)?.Error);

        var calls = MultivocalRunLog.LoadCalls(store.FolderOf(runId))!.Calls;
        string ModelOf(string stage) => Assert.Single(calls.Where(c => c.Stage == stage).Select(c => c.ModelRequested).Distinct());
        Assert.Equal("small-model", ModelOf("screening"));
        Assert.Equal("other-model", ModelOf("screening-second"));
        Assert.Equal("small-model", ModelOf("citation-check"));
        Assert.Equal("large-model", ModelOf("extraction"));
        Assert.Equal(calls.Count(c => c.Stage == "screening-second"), second.Prompts.Count);
        Assert.All(second.Prompts, p => Assert.Contains("SECOND, INDEPENDENT", p));

        var file = screener.Load(runId)!;
        Assert.Equal("small-model", file.Model);
        Assert.Equal("other-model", file.SecondModel);
        Assert.Contains("the second by other-model", File.ReadAllText(Path.Join(store.FolderOf(runId), RunStore.ProtocolFile)));
        var input = reporter.LoadInput(runId)!;
        Assert.Contains("The first screening was made by small-model and the second by other-model", MultivocalScreeningText.Method(file));
        string aiUse = MultivocalPaper.AiUse(input, writer.Load(runId)!);
        Assert.Contains("other-model answered the second screenings", aiUse);
        Assert.DoesNotContain("same model", aiUse);
    }
}
