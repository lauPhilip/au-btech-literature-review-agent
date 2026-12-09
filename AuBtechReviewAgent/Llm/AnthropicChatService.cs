using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The client for Claude on Anthropic's Messages API (#1365, decision 0020), through the official Anthropic SDK. Claude's
// OpenAI layer is meant for testing only and refuses JSON mode, so Claude is not called through
// OpenAICompatibleChatService. It does what that client does for the review: the prompt in, the text blocks out, never
// streamed. Current Claude models refuse temperature and top_p, so none is sent and every call runs at the model's
// default; the metadata says so and the call log records no temperature. JSON is asked for in the prompt and checked by
// LlmJson's validator, as for every model. The reasoning effort (the stage's, or the default) goes in output_config;
// "none" becomes "low", the least Claude takes. Models with a server-side refusal fallback get it, so a declined request
// is answered by the model Anthropic recommends; the model that answered is in the call log. A refusal that stands is an
// error. The SDK does not retry (RecordingChatCompletionService does), and an API error becomes the same
// HttpOperationException as the OpenAI client throws, so a refused key, a 429 and Retry-After work as before.
public sealed class AnthropicChatService : IChatCompletionService
{
    public const string FallbackBeta = "server-side-fallback-2026-07-01";

    public const int MaxTokens = 16000;

    private static readonly HashSet<string> FallbackModels = new(StringComparer.Ordinal)
    {
        "claude-opus-5-5", "claude-opus-5", "claude-sonnet-5-5", "claude-fable-5-2", "claude-fable-5-1",
    };

    private readonly AnthropicClient _client;
    private readonly string _model;
    private readonly string _reasoningEffort;
    private readonly IReadOnlyDictionary<string, string> _stageEfforts;

    public AnthropicChatService(string model, string apiKey, string reasoningEffort = "", IReadOnlyDictionary<string, string>? stageEfforts = null,
        HttpClient? http = null, string? baseUrl = null)
    {
        _model = model;
        _reasoningEffort = reasoningEffort?.Trim() ?? "";
        _stageEfforts = stageEfforts ?? new Dictionary<string, string>();
        _client = new AnthropicClient
        {
            ApiKey = apiKey,
            MaxRetries = 0,
            Timeout = TimeSpan.FromMinutes(10),
            HttpClient = http ?? new HttpClient { Timeout = TimeSpan.FromMinutes(10) },
            BaseUrl = string.IsNullOrWhiteSpace(baseUrl) ? "https://api.anthropic.com" : baseUrl.TrimEnd('/'),
        };
    }

    public IReadOnlyDictionary<string, object?> Attributes { get; } = new Dictionary<string, object?>();

    public static string EffortFor(string effort) => (effort ?? "").Trim().ToLowerInvariant() switch
    {
        "" => "",
        "none" or "minimal" => "low",
        var e => e,
    };

    public static bool HasFallback(string model) => FallbackModels.Contains(model.Trim());

    public async Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, CancellationToken cancellationToken = default)
    {
        string stage = LlmStage.Name;
        string effort = EffortFor(_stageEfforts.TryGetValue(stage, out var e) && !string.IsNullOrWhiteSpace(e) ? e : _reasoningEffort);
        var request = BuildRequest(_model, chatHistory, effort);
        BetaMessage answer;
        try
        {
            answer = await _client.Beta.Messages.Create(request, cancellationToken);
        }
        catch (AnthropicApiException ex)
        {
            var status = (HttpStatusCode)(int)ex.StatusCode;
            string body = ex.ResponseBody ?? "";
            throw new HttpOperationException(status, body, $"The model server answered {(int)status}{OpenAICompatibleChatService.ErrorDetail(body)}.", ex);
        }

        if (answer.StopReason == "refusal")
            throw new InvalidOperationException("Claude declined to answer this request.");
        string text = string.Concat(answer.Content.Select(b => b.TryPickText(out BetaTextBlock? t) ? t.Text : ""));
        var content = new ChatMessageContent(AuthorRole.Assistant, text) { ModelId = answer.Model.Raw() };
        content.Metadata = new Dictionary<string, object?>
        {
            ["ReasoningEffort"] = effort.Length > 0 ? effort : null,
            ["TemperatureOmitted"] = true,
            ["Usage"] = UsageJson(answer.Usage.InputTokens, answer.Usage.CacheReadInputTokens, answer.Usage.CacheCreationInputTokens, answer.Usage.OutputTokens),
        };
        return new[] { content };
    }

    public static MessageCreateParams BuildRequest(string model, ChatHistory history, string effort)
    {
        var messages = new List<BetaMessageParam>();
        var system = new List<string>();
        foreach (var m in history)
        {
            if (m.Role == AuthorRole.System) system.Add(m.Content ?? "");
            else if (m.Role == AuthorRole.Assistant) messages.Add(new BetaAssistantMessageParam { Content = m.Content ?? "" });
            else messages.Add(new BetaUserMessageParam { Content = m.Content ?? "" });
        }
        var request = new MessageCreateParams { Model = model, MaxTokens = MaxTokens, Messages = messages };
        if (system.Count > 0) request = request with { System = string.Join("\n\n", system) };
        if (effort.Length > 0) request = request with { OutputConfig = new BetaOutputConfig { Effort = effort } };
        if (HasFallback(model)) request = request with { Betas = [FallbackBeta], Fallbacks = new Default() };
        return request;
    }

    public static string UsageJson(long input, long? cacheRead, long? cacheWrite, long output) => new JsonObject
    {
        ["prompt_tokens"] = input + (cacheRead ?? 0) + (cacheWrite ?? 0),
        ["completion_tokens"] = output,
        ["cached_tokens"] = cacheRead ?? 0,
        ["total_tokens"] = input + (cacheRead ?? 0) + (cacheWrite ?? 0) + output,
    }.ToJsonString();

    public async IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var all = await GetChatMessageContentsAsync(chatHistory, executionSettings, kernel, cancellationToken);
        foreach (var m in all) yield return new StreamingChatMessageContent(m.Role, m.Content) { ModelId = m.ModelId };
    }
}
