using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

/// <summary>A chat service that can say which model a stage's calls go to, so the call log records it.</summary>
public interface IStageModels
{
    string ModelFor(string stage);
}

/// <summary>
/// Sends each call to the client of the model its stage (<see cref="LlmStage.Name"/>, set around every call) goes to
/// (<see cref="LlmOptions.ModelFor"/>): the fast model for <see cref="LlmOptions.FastStages"/>, the second screener's
/// model for the second screening, and the main model for every stage whose model has no client of its own. No prompt
/// code has to know about it.
/// </summary>
public sealed class StageRoutedChatService : IChatCompletionService, IStageModels
{
    private readonly IChatCompletionService _main;
    private readonly IReadOnlyDictionary<string, IChatCompletionService> _byModel;
    private readonly LlmOptions _options;

    public StageRoutedChatService(IChatCompletionService main, IChatCompletionService fast, LlmOptions options)
        : this(main, options, options.HasFastModel ? new[] { (options.FastModel.Trim(), fast) } : Array.Empty<(string, IChatCompletionService)>())
    {
    }

    /// <summary>A router over the main client and the clients of the other models a stage can go to (<see cref="LlmOptions.ModelFor"/>).</summary>
    /// <param name="main">The client of <see cref="LlmOptions.Model"/>, for every stage whose model has no client below.</param>
    /// <param name="options">The settings that say which model each stage goes to.</param>
    /// <param name="others">The clients of the other models, by model name; the first client named for a model is used.</param>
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
    /// <summary>
    /// The chat service of a systematic review: <see cref="Create"/> for the main model, routed to a second client for
    /// the checks when <see cref="LlmOptions.FastModel"/> is set, and to another for the second screening when
    /// <see cref="LlmOptions.SecondScreenerModel"/> names a model that has no client yet. Each model's calls pass a gate
    /// shared by every run on the server (<see cref="ModelCallLimiter"/>), sized from its stage width and <paramref name="concurrentRuns"/>.
    /// </summary>
    public static IChatCompletionService CreateForReview(LlmOptions options, string mistralApiKey, int concurrentRuns = 3)
    {
        var main = Limited(options, mistralApiKey, concurrentRuns);
        var others = new List<(string, IChatCompletionService)>();
        if (options.HasFastModel) others.Add((options.FastModel.Trim(), Limited(options.ForFastModel(), mistralApiKey, concurrentRuns)));
        string second = options.SecondScreenerModel.Trim();
        if (options.HasSecondScreenerModel && !second.Equals(options.Model.Trim(), StringComparison.Ordinal))
            others.Add((second, Limited(options.ForSecondScreener(), mistralApiKey, concurrentRuns)));
        return others.Count == 0 ? main : new StageRoutedChatService(main, options, others.ToArray());
    }

    private static IChatCompletionService Limited(LlmOptions options, string mistralApiKey, int concurrentRuns)
    {
        string endpoint = options.IsOpenAICompatible ? options.BaseUrl : MistralEndpoint(options);
        string key = options.IsOpenAICompatible ? options.ApiKey : mistralApiKey;
        var gate = ModelCallLimiter.GateFor(endpoint, options.Model, key, ModelCallLimiter.CapacityFor(options.QualityParallelism, concurrentRuns));
        return new LimitedChatService(Create(options, mistralApiKey), gate);
    }

    /// <summary>
    /// The Mistral chat completions API, which follows the OpenAI format, at its global endpoint and list price. Lau
    /// chose this default on 27 November 2026: the EU endpoint costs 1.1 times as much.
    /// </summary>
    public const string MistralBaseUrl = "https://api.mistral.ai/v1";

    /// <summary>
    /// Mistral's EU regional endpoint: requests sent there are processed in the EU, at 1.1 times the list price. A server
    /// chooses it by setting Llm:MistralBaseUrl to this address.
    /// </summary>
    public const string MistralEuUrl = "https://api.eu.mistral.ai/v1";

    /// <summary>
    /// The Mistral address a run calls: <see cref="LlmOptions.MistralBaseUrl"/> when it is an https address, else the
    /// default, so a mistyped setting never sends a key in clear text or to a relative path.
    /// </summary>
    public static string MistralEndpoint(LlmOptions options) =>
        Uri.TryCreate(options.MistralBaseUrl?.Trim(), UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps
            ? url.ToString().TrimEnd('/')
            : MistralBaseUrl;

    // One client for every run, so connections are reused instead of opened per run.
    private static readonly HttpClient MistralHttp = new() { Timeout = TimeSpan.FromMinutes(10) };

    /// <summary>
    /// Mistral is called on its chat completions API directly rather than through the Semantic Kernel connector.
    /// The connector has no thinking chunk, so a reasoning model's whole chunk list reached the JSON reader, which
    /// took the thinking chunk for the answer: every structured answer failed validation and was asked for twice.
    /// </summary>
    public static IChatCompletionService Create(LlmOptions options, string mistralApiKey)
    {
        if (options.IsOpenAICompatible)
            return new OpenAICompatibleChatService(options.BaseUrl, options.Model, options.ApiKey);

        return new OpenAICompatibleChatService(MistralEndpoint(options), options.Model, mistralApiKey, MistralHttp, options.ReasoningEffort);
    }
}
