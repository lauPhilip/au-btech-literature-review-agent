using AuBtechReviewAgent;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// What a multivocal run keeps on file about its model calls. Issue #1367, decision 0022: the answers the code rejected
/// are kept in llm-answers.json.gz, after those of earlier starts, and a development server keeps every answer by its
/// prompt's fingerprint. Issue #1376: a model that takes no temperature (Claude, or an OpenAI or Gemini model that
/// refused it) runs at its default, so the protocol and the screening texts say "the model's default temperature" then,
/// as the systematic review's do since #1371; a run at temperature 0 keeps its words.
/// </summary>
public class MultivocalRunRecordTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "mlrrecord-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    /// <summary>A model that answers as the fake does and says it took no temperature, as AnthropicChatService does.</summary>
    private sealed class NoTemperature(IChatCompletionService inner) : IChatCompletionService
    {
        public IReadOnlyDictionary<string, object?> Attributes => inner.Attributes;

        public async Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null,
            Kernel? kernel = null, CancellationToken cancellationToken = default)
        {
            var answers = await inner.GetChatMessageContentsAsync(chatHistory, executionSettings, kernel, cancellationToken);
            return answers.Select(a => new ChatMessageContent(a.Role, a.Content, a.ModelId, metadata: new Dictionary<string, object?> { ["TemperatureOmitted"] = true })).ToList();
        }

        public IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null,
            Kernel? kernel = null, CancellationToken cancellationToken = default) => inner.GetStreamingChatMessageContentsAsync(chatHistory, executionSettings, kernel, cancellationToken);
    }

    [Fact]
    public void TheProtocolPlansTheScreeningsAtTheModelsDefaultWhenItTakesNone()
    {
        var plan = MultivocalPlan.Example("grey");
        string atDefault = MultivocalProtocol.Write(plan, Guid.Empty, DateTime.UnixEpoch, temperature: MethodsSectionWriter.DefaultTemperature);
        string twoAtDefault = MultivocalProtocol.Write(plan, Guid.Empty, DateTime.UnixEpoch, screeningModel: "a", secondScreenerModel: "b",
            temperature: MethodsSectionWriter.DefaultTemperature);

        Assert.Contains("Both screenings are the same model at the model's default temperature, so kappa", atDefault);
        Assert.Contains("the second by b, both at the model's default temperature. ", twoAtDefault);
        Assert.DoesNotContain("temperature 0", atDefault + twoAtDefault);
        Assert.Contains("Both screenings are the same model at temperature 0, so kappa", MultivocalProtocol.Write(plan, Guid.Empty, DateTime.UnixEpoch));
        Assert.Contains("the same model at the model's default temperature",
            new MultivocalPlanner(new RunStore(_root)) { ScreeningTemperature = MethodsSectionWriter.DefaultTemperature }.Protocol(plan, Guid.Empty, DateTime.UnixEpoch));
    }

    private sealed record Run(RunStore Store, Guid RunId, string Key, MultivocalScreener Screener, MultivocalRunner Runner)
    {
        public string Folder => Store.FolderOf(RunId);
    }

    private async Task<Run> GreyRun(IChatCompletionService model, bool keepAll = false)
    {
        IChatCompletionService Chat() => LlmRecording.Current ?? model;
        var store = new RunStore(_root);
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
        var runner = new MultivocalRunner(store, searcher, screener, assessor, mapper, extractor, synthesiser, pages, null, () => model, "fake-model")
            { KeepAllAnswers = keepAll };
        return new Run(store, runId, key, screener, runner);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectedAnswersAreKeptAcrossStartsAndEveryAnswerOnADevelopmentServer(bool keepAll)
    {
        bool broken = true;
        var model = new FakeChatService().RespondsWith(p => broken && p.Contains("You build the systematic map") ? "{}" : ModuleKit.RespondMultivocal(p));
        var run = await GreyRun(model, keepAll);

        await run.Runner.RunAsync(run.RunId, run.Key);
        Assert.StartsWith("Proposing the map stopped:", run.Runner.StatusOf(run.RunId)!.Error);
        var first = LlmAnswerLog.Read(run.Folder)!;
        var rejected = first.Answers.Where(a => a.Rejected).ToList();
        Assert.NotEmpty(rejected);
        Assert.All(rejected, a => Assert.Equal(("map", "{}"), (a.Stage, a.Answer)));
        Assert.All(rejected, a => Assert.False(string.IsNullOrWhiteSpace(a.Problem)));

        broken = false;
        await run.Runner.RunAsync(run.RunId, run.Key);
        Assert.Null(run.Runner.StatusOf(run.RunId)!.Error);
        var log = LlmAnswerLog.Read(run.Folder)!;
        Assert.Equal(first.Answers.Select(a => a.ResponseSha256), log.Answers.Take(first.Answers.Count).Select(a => a.ResponseSha256));
        var calls = MultivocalRunLog.LoadCalls(run.Folder)!.Calls;
        if (keepAll)
        {
            Assert.Equal(LlmAnswerLog.KeptAll, log.Kept);
            Assert.Equal(calls.Where(c => c.Outcome == "ok").Select(c => c.PromptSha256), log.Answers.Select(a => a.PromptSha256));
            Assert.Contains(log.Answers, a => a.Stage == "extraction" && !a.Rejected);
        }
        else
        {
            Assert.Equal(LlmAnswerLog.KeptRejected, log.Kept);
            Assert.All(log.Answers, a => Assert.True(a.Rejected && a.PromptSha256 == null));
        }
        Assert.Contains(LlmAnswerLog.FileName, new MultivocalModule().ArchiveFiles);
        File.WriteAllText(Path.Join(run.Folder, LlmAnswerLog.FileName), "not gzip");
        Assert.Empty(LlmAnswerLog.TryRead(run.Folder));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheScreeningTextsSayWhatTemperatureTheScreeningsRanAt(bool omitted)
    {
        IChatCompletionService model = new FakeChatService().RespondsWith(ModuleKit.RespondMultivocal);
        if (omitted) model = new NoTemperature(model);
        var run = await GreyRun(model);

        await run.Runner.RunAsync(run.RunId, run.Key);
        Assert.Null(run.Runner.StatusOf(run.RunId)?.Error);

        var file = run.Screener.Load(run.RunId)!;
        string method = MultivocalScreeningText.Method(file);
        string agreement = MultivocalScreeningText.AiUseAgreement(file, bothPools: false);
        if (omitted)
        {
            Assert.Equal(MethodsSectionWriter.DefaultTemperature, file.Temperature);
            Assert.Contains("Both screenings are the same model at the model's default temperature, so κ", method);
            Assert.Contains("Both screenings were the same model at the model's default temperature, so kappa", agreement);
            Assert.Contains("both at the model's default temperature. ", MultivocalScreeningText.TwoModels(new MultivocalScreeningFile
                { Model = "a", SecondModel = "b", Temperature = file.Temperature }));
        }
        else
        {
            Assert.Null(file.Temperature);
            Assert.DoesNotContain("\"Temperature\"", File.ReadAllText(Path.Join(run.Folder, MultivocalScreener.ScreeningFile)));
            Assert.Contains("Both screenings are the same model at temperature 0, so κ", method);
            Assert.Contains("Both screenings were the same model at temperature 0, so kappa", agreement);
        }
    }
}
