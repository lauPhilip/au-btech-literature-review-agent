using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AuBtechReviewAgent;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// Llm:StageReasoningEffort (#1036): a stage in the map is sent its own reasoning_effort, every other stage the default,
// and llm-calls.json records the effort that was actually sent. A server that rejects one effort keeps getting the others.
// The startup check stops on an effort outside none, low, medium and high, and warns about stage names no call uses.
// LlmOptions.KnownStages is checked against every stage label passed to LlmStage.Begin in the app and the multivocal steps.
public class StageReasoningEffortTests
{
    private sealed class EffortHandler : HttpMessageHandler
    {
        private readonly string? _rejects;
        public EffortHandler(string? rejects = null) => _rejects = rejects;
        public List<string> Bodies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string body = await request.Content!.ReadAsStringAsync(cancellationToken);
            lock (Bodies) Bodies.Add(body);
            if (_rejects != null && body.Contains($"\"reasoning_effort\":\"{_rejects}\""))
                return new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent("""{"message":"reasoning_effort: unexpected value"}""", Encoding.UTF8, "application/json"),
                };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"model":"mistral-large-latest","choices":[{"message":{"content":"ok"}}]}""", Encoding.UTF8, "application/json"),
            };
        }
    }

    private static (RecordingChatCompletionService Chat, EffortHandler Handler) Client(Dictionary<string, string> stages, string? rejects = null)
    {
        var handler = new EffortHandler(rejects);
        var inner = new OpenAICompatibleChatService(LlmFactory.MistralBaseUrl, "mistral-large-latest", "key", new HttpClient(handler), "low", stages);
        return (new RecordingChatCompletionService(inner, "mistral-large-latest"), handler);
    }

    private static async Task CallAs(IChatCompletionService chat, string stage)
    {
        using (LlmStage.Begin(stage))
            await chat.GetChatMessageContentAsync("prompt");
    }

    [Fact]
    public async Task AStageInTheMapIsSentItsOwnEffortAndTheOthersTheDefault()
    {
        var (chat, handler) = Client(new Dictionary<string, string> { ["style"] = "none", ["theme-repeats"] = "Medium" });
        await CallAs(chat, "style");
        await CallAs(chat, "extraction");
        await CallAs(chat, "theme-repeats");

        Assert.Contains("\"reasoning_effort\":\"none\"", handler.Bodies[0]);
        Assert.Contains("\"reasoning_effort\":\"low\"", handler.Bodies[1]);
        Assert.Contains("\"reasoning_effort\":\"medium\"", handler.Bodies[2]);
        Assert.Equal(new string?[] { "none", "low", "medium" }, chat.Calls.OrderBy(c => c.Sequence).Select(c => c.ReasoningEffort));
    }

    [Fact]
    public async Task AnEmptyMapSendsTheDefaultToEveryStage()
    {
        var (chat, handler) = Client(new Dictionary<string, string>());
        await CallAs(chat, "style");
        await CallAs(chat, "citation-repair");
        Assert.All(handler.Bodies, b => Assert.Contains("\"reasoning_effort\":\"low\"", b));
        Assert.All(chat.Calls, c => Assert.Equal("low", c.ReasoningEffort));
    }

    [Fact]
    public async Task ARejectedStageEffortIsDroppedAndRecordedAsNotSentWhileTheDefaultStays()
    {
        var (chat, handler) = Client(new Dictionary<string, string> { ["style"] = "none" }, rejects: "none");
        await CallAs(chat, "style");
        await CallAs(chat, "style");
        await CallAs(chat, "extraction");

        Assert.Equal(4, handler.Bodies.Count);
        Assert.Contains("\"reasoning_effort\":\"none\"", handler.Bodies[0]);
        Assert.DoesNotContain("reasoning_effort", handler.Bodies[1]);
        Assert.DoesNotContain("reasoning_effort", handler.Bodies[2]);
        Assert.Contains("\"reasoning_effort\":\"low\"", handler.Bodies[3]);
        Assert.Equal(new string?[] { null, null, "low" }, chat.Calls.OrderBy(c => c.Sequence).Select(c => c.ReasoningEffort));
    }

    [Fact]
    public void TheStartupCheckStopsOnAnUnknownEffortAndWarnsAboutUnknownStages()
    {
        Assert.Empty(new LlmOptions().CheckStageReasoningEffort());
        Assert.Empty(new LlmOptions { StageReasoningEffort = { ["style"] = "none", ["artifact"] = "high" } }.CheckStageReasoningEffort());

        var error = Assert.Throws<InvalidOperationException>(() => new LlmOptions { StageReasoningEffort = { ["style"] = "minimal" } }.CheckStageReasoningEffort());
        Assert.Contains("style = 'minimal'", error.Message);

        string warning = Assert.Single(new LlmOptions { StageReasoningEffort = { ["stlye"] = "none" } }.CheckStageReasoningEffort());
        Assert.Contains("stlye", warning);
        Assert.Contains("theme-repeats", warning);
    }

    [Fact]
    public void AStageThatGoesToTheFastModelIsWarnedAboutAndTheFastClientHasNoMap()
    {
        var options = new LlmOptions { FastModel = "mistral-small-latest", StageReasoningEffort = { ["screening"] = "none" } };
        Assert.Contains("screening", Assert.Single(options.CheckStageReasoningEffort()));
        Assert.Empty(options.ForFastModel().StageReasoningEffort);
        Assert.Equal("none", options.ReasoningEffortFor("screening"));
        Assert.Equal("low", options.ReasoningEffortFor("style"));
    }

    [Fact]
    public void KnownStagesHoldEveryStageTheCodeSets()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Join(root, "AuBtechReviewAgent.sln"))) root = Path.GetDirectoryName(root);
        if (root == null) return;
        var begun = Directory.EnumerateFiles(Path.Join(root, "AuBtechReviewAgent"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "LlmStage\\.Begin\\(\"([^\"]+)\"").Select(m => m.Groups[1].Value))
            .Concat(MultivocalProgress.Steps.Select(s => s.Key))
            .Concat(new[] { MultivocalScreener.FirstStage, MultivocalScreener.SecondStage })
            .Distinct().ToList();

        Assert.NotEmpty(begun);
        Assert.Empty(begun.Where(s => !LlmOptions.KnownStages.Contains(s)));
    }
}
