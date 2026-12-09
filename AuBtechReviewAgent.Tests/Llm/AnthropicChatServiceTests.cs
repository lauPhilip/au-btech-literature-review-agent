using System.Net;
using System.Text;
using System.Text.Json;
using AuBtechReviewAgent;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// Claude on its Messages API (#1365): what a request carries (no temperature, the effort in output_config, the refusal
// fallback on the models that have one), how the answer is read (text blocks only, usage for the call log), and how an
// API error or a refusal reaches the rest of the app. No other test covered this client, so it has its own class.
public class AnthropicChatServiceTests
{
    private sealed class MessagesHandler(HttpStatusCode status = HttpStatusCode.OK, string? answer = null) : HttpMessageHandler
    {
        public List<(string Path, string Body, string Headers)> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.RequestUri!.AbsolutePath, body, request.Headers.ToString()));
            return new HttpResponseMessage(status) { Content = new StringContent(answer ?? Answer("end_turn"), Encoding.UTF8, "application/json") };
        }
    }

    private static string Answer(string stopReason) => $$$"""
        {"id":"msg_1","type":"message","role":"assistant","model":"claude-opus-5-5",
         "content":[{"type":"thinking","thinking":"","signature":"sig"},{"type":"text","text":"{\"include\":true}"}],
         "stop_reason":"{{{stopReason}}}","stop_sequence":null,
         "usage":{"input_tokens":100,"output_tokens":20,"cache_read_input_tokens":40,"cache_creation_input_tokens":0}}
        """;

    private static AnthropicChatService Client(MessagesHandler handler, string model = "claude-opus-5-5", string effort = "low",
        Dictionary<string, string>? stages = null) =>
        new(model, "test-key", effort, stages, new HttpClient(handler), "https://api.anthropic.test");

    [Fact]
    public async Task ARequestCarriesNoTemperatureAndTheEffortInOutputConfig()
    {
        var handler = new MessagesHandler();
        var chat = new RecordingChatCompletionService(Client(handler), "claude-opus-5-5");
        var history = new ChatHistory();
        history.AddSystemMessage("You screen records.");
        history.AddUserMessage("Screen this record");
        using (LlmStage.Begin("screening"))
            await chat.GetChatMessageContentsAsync(history, LlmJson.JsonMode(0.0));

        var (path, body, headers) = handler.Requests.Single();
        Assert.Equal("/v1/messages", path);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.Equal("claude-opus-5-5", root.GetProperty("model").GetString());
        Assert.Equal(AnthropicChatService.MaxTokens, root.GetProperty("max_tokens").GetInt32());
        Assert.Equal("low", root.GetProperty("output_config").GetProperty("effort").GetString());
        Assert.Equal("You screen records.", root.GetProperty("system").GetString());
        Assert.Equal("default", root.GetProperty("fallbacks").GetString());
        Assert.False(root.TryGetProperty("temperature", out _));
        Assert.False(root.TryGetProperty("top_p", out _));
        Assert.False(root.TryGetProperty("response_format", out _));
        Assert.Contains(AnthropicChatService.FallbackBeta, headers);
        Assert.Contains("test-key", headers);

        var call = chat.Calls.Single();
        Assert.Null(call.Temperature);
        Assert.Equal("low", call.ReasoningEffort);
        Assert.Equal("claude-opus-5-5", call.ModelReported);
        Assert.Contains("140", call.Usage);
    }

    [Theory]
    [InlineData("none", "", "low")]
    [InlineData("low", "style=high", "high")]
    [InlineData("", "", null)]
    public async Task TheEffortFollowsTheStageAndNoneBecomesLow(string effort, string stageEntry, string? sent)
    {
        var handler = new MessagesHandler();
        var stages = stageEntry.Length == 0 ? null : new Dictionary<string, string> { [stageEntry.Split('=')[0]] = stageEntry.Split('=')[1] };
        using (LlmStage.Begin("style"))
            await Client(handler, "claude-haiku-5-5", effort, stages).GetChatMessageContentAsync("Edit this");

        using var json = JsonDocument.Parse(handler.Requests.Single().Body);
        string? actual = json.RootElement.TryGetProperty("output_config", out var config) ? config.GetProperty("effort").GetString() : null;
        Assert.Equal(sent, actual);
        Assert.False(json.RootElement.TryGetProperty("fallbacks", out _));
    }

    [Fact]
    public async Task TheAnswerIsTheTextBlocksOnly()
    {
        var reply = await Client(new MessagesHandler()).GetChatMessageContentAsync("Screen this record");
        Assert.Equal("{\"include\":true}", reply.Content);
    }

    [Fact]
    public async Task ARefusedKeyEndsTheRunAsWithTheOtherProviders()
    {
        var handler = new MessagesHandler(HttpStatusCode.Unauthorized,
            """{"type":"error","error":{"type":"authentication_error","message":"invalid x-api-key"}}""");
        var error = await Assert.ThrowsAsync<HttpOperationException>(() => Client(handler).GetChatMessageContentAsync("hello"));

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.Contains("invalid x-api-key", error.Message);
        Assert.NotNull(ModelKeyRefusedException.From(error));
    }

    [Fact]
    public async Task ARefusalThatStandsIsAnError()
    {
        var handler = new MessagesHandler(answer: Answer("refusal"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Client(handler).GetChatMessageContentAsync("hello"));
    }
}
