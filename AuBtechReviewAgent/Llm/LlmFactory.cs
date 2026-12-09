using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Creates the chat service a review talks to. A systematic review gets the main model's client, routed by
// StageRoutedChatService to a second client for the checks when Llm:FastModel is set, and to another for the second
// screening when Llm:SecondScreenerModel names a model that has no client yet. The router sends each call to the client
// of the model its stage (LlmStage.Name, set around every call) goes to (LlmOptions.ModelFor); the first client named for
// a model is used, and the main client takes every stage whose model has no client. No prompt code has to know about it,
// and IStageModels lets the call log record which model a stage used. Each model's calls pass a gate shared by every
// run on the server (ModelCallLimiter), sized from its stage width and the runs that may run at once.
//
// Mistral is called on its chat completions API (the OpenAI format) directly, through one shared HttpClient so
// connections are reused, rather than through the Semantic Kernel connector: the connector has no thinking chunk, so a
// reasoning model's whole chunk list reached the JSON reader, which took the thinking chunk for the answer, and every
// structured answer failed validation and was asked for twice. The global endpoint at list price is the default (Lau's
// choice, 27 November 2026); the EU endpoint processes requests in the EU at 1.1 times the price and is chosen by setting
// Llm:MistralBaseUrl. A setting that is not an https address falls back to the default, so a mistyped setting never sends
// a key in clear text or to a relative path. OpenAI and Gemini (#1120) go through the same client at their profile's
// address (ModelProvider), with the key the caller passes; only OpenAICompatible uses Llm:ApiKey instead. Claude goes
// through AnthropicChatService on its Messages API (#1365).
public interface IStageModels
{
    string ModelFor(string stage);
}

public sealed class StageRoutedChatService : IChatCompletionService, IStageModels
{
    private readonly IChatCompletionService _main;
    private readonly IReadOnlyDictionary<string, IChatCompletionService> _byModel;
    private readonly LlmOptions _options;

    public StageRoutedChatService(IChatCompletionService main, IChatCompletionService fast, LlmOptions options)
        : this(main, options, options.HasFastModel ? new[] { (options.FastModel.Trim(), fast) } : Array.Empty<(string, IChatCompletionService)>())
    {
    }

    public StageRoutedChatService(IChatCompletionService main, LlmOptions options, params (string Model, IChatCompletionService Client)[] others)
    {
        _main = main;
        _options = options;
        var byModel = new Dictionary<string, IChatCompletionService>(StringComparer.Ordinal);
        foreach (var (model, client) in others) byModel.TryAdd(model, client);
        _byModel = byModel;
    }

    public IReadOnlyDictionary<string, object?> Attributes => _main.Attributes;

    public string ModelFor(string stage) => _options.ModelFor(stage);

    private IChatCompletionService For(string stage) => _byModel.TryGetValue(_options.ModelFor(stage), out var client) ? client : _main;

    public Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, CancellationToken cancellationToken = default) =>
        For(LlmStage.Name).GetChatMessageContentsAsync(chatHistory, executionSettings, kernel, cancellationToken);

    public IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, CancellationToken cancellationToken = default) =>
        For(LlmStage.Name).GetStreamingChatMessageContentsAsync(chatHistory, executionSettings, kernel, cancellationToken);
}

public static class LlmFactory
{
    public static IChatCompletionService CreateForReview(LlmOptions options, string apiKey, int concurrentRuns = 3)
    {
        var main = Limited(options, apiKey, concurrentRuns);
        var others = new List<(string, IChatCompletionService)>();
        if (options.HasFastModel) others.Add((options.FastModel.Trim(), Limited(options.ForFastModel(), apiKey, concurrentRuns)));
        string second = options.SecondScreenerModel.Trim();
        if (options.HasSecondScreenerModel && !second.Equals(options.Model.Trim(), StringComparison.Ordinal))
            others.Add((second, Limited(options.ForSecondScreener(), apiKey, concurrentRuns)));
        return others.Count == 0 ? main : new StageRoutedChatService(main, options, others.ToArray());
    }

    private static IChatCompletionService Limited(LlmOptions options, string apiKey, int concurrentRuns)
    {
        string endpoint = Endpoint(options);
        string key = options.IsOpenAICompatible ? options.ApiKey : apiKey;
        var gate = ModelCallLimiter.GateFor(endpoint, options.Model, key, ModelCallLimiter.CapacityFor(options.QualityParallelism, concurrentRuns));
        return new LimitedChatService(Create(options, apiKey), gate);
    }

    public const string MistralBaseUrl = "https://api.mistral.ai/v1";

    public const string MistralEuUrl = "https://api.eu.mistral.ai/v1";

    public static string MistralEndpoint(LlmOptions options) =>
        Uri.TryCreate(options.MistralBaseUrl?.Trim(), UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps
            ? url.ToString().TrimEnd('/')
            : MistralBaseUrl;

    public static string Endpoint(LlmOptions options) =>
        options.IsOpenAICompatible ? options.BaseUrl : options.IsMistral ? MistralEndpoint(options) : options.ProviderProfile.BaseUrl;

    private static readonly HttpClient ProviderHttp = new() { Timeout = TimeSpan.FromMinutes(10) };

    public static IChatCompletionService Create(LlmOptions options, string apiKey)
    {
        if (options.IsOpenAICompatible)
            return new OpenAICompatibleChatService(options.BaseUrl, options.Model, options.ApiKey);

        if (options.ProviderProfile == ModelProvider.Anthropic)
            return new AnthropicChatService(options.Model, apiKey, options.ReasoningEffort, options.StageReasoningEffort, ProviderHttp);

        return new OpenAICompatibleChatService(Endpoint(options), options.Model, apiKey, ProviderHttp, options.ReasoningEffort, options.StageReasoningEffort);
    }
}
