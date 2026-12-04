using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

/// <summary>One call to the language model, as written to llm-calls.json.</summary>
public class LlmCallRecord
{
    public int Sequence { get; set; }
    public string Stage { get; set; } = "";
    public string StartedUtc { get; set; } = "";
    public long DurationMs { get; set; }
    public string ModelRequested { get; set; } = "";
    public string? ModelReported { get; set; }
    public double? Temperature { get; set; }
    /// <summary>The reasoning_effort the call was sent with ("low"), or null when none was sent.</summary>
    public string? ReasoningEffort { get; set; }
    public int Attempts { get; set; }
    public string Outcome { get; set; } = "";
    public string PromptSha256 { get; set; } = "";
    public int PromptChars { get; set; }
    public string? ResponseSha256 { get; set; }
    public int ResponseChars { get; set; }
    public string? Usage { get; set; }
}

/// <summary>What a run was produced with, so it can be described and repeated (stored in the run ledger).</summary>
public class RunSettingsRecord
{
    public string Model { get; set; } = "";

    /// <summary>The second model that took some stages (Llm:FastModel), or null when one model made every call.</summary>
    public string? FastModel { get; set; }

    /// <summary>
    /// The model of the second screening when it was not the first screening's (Llm:SecondScreenerModel, #777); null
    /// otherwise, and then left out of the ledger, so a run without it writes what it wrote before.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SecondScreenerModel { get; set; }
    public string AppVersion { get; set; } = "";
    public Dictionary<string, double> StageTemperatures { get; set; } = new();
    public int LlmCalls { get; set; }
    public int LlmRetries { get; set; }
    public int LlmFailures { get; set; }

    /// <summary>Hash over the hashes of every prompt sent, in order. Two runs with the same value sent identical prompts.</summary>
    public string PromptSequenceSha256 { get; set; } = "";
}

/// <summary>
/// Labels the model calls made inside a using-block with a pipeline stage ("screening", "outline", ...),
/// so the call log can say which stage every call belonged to.
/// </summary>
public static class LlmStage
{
    private static readonly AsyncLocal<string?> Current = new();
    public static string Name => Current.Value ?? "unlabelled";

    public static IDisposable Begin(string stage)
    {
        string? previous = Current.Value;
        Current.Value = stage;
        return new Restore(previous);
    }

    private sealed class Restore : IDisposable
    {
        private readonly string? _previous;
        public Restore(string? previous) => _previous = previous;
        public void Dispose() => Current.Value = _previous;
    }
}

/// <summary>
/// The recording chat service of the run that is running in this async flow, so services that ask a factory for a
/// chat service (the multivocal module's steps) use the run's recorder and their calls land in its llm-calls.json.
/// Outside a scope, <see cref="Current"/> is null and the factory makes a plain service.
/// </summary>
public static class LlmRecording
{
    private static readonly AsyncLocal<RecordingChatCompletionService?> Ambient = new();
    public static RecordingChatCompletionService? Current => Ambient.Value;

    public static IDisposable Begin(RecordingChatCompletionService recorder)
    {
        var previous = Ambient.Value;
        Ambient.Value = recorder;
        return new Restore(previous);
    }

    private sealed class Restore : IDisposable
    {
        private readonly RecordingChatCompletionService? _previous;
        public Restore(RecordingChatCompletionService? previous) => _previous = previous;
        public void Dispose() => Ambient.Value = _previous;
    }
}

/// <summary>
/// Wraps the Mistral chat service for one run. It (1) retries rate-limit (429) and temporary server errors
/// (<see cref="LlmRetryPolicy"/>: the server's Retry-After when it sends one, exponential backoff otherwise), so a
/// busy moment does not break a run halfway, and (2) records every call:
/// stage, model, temperature, duration, token usage and SHA-256 hashes of the prompt and the response.
/// Prompts themselves are not stored (they contain whole paper excerpts), only their fingerprints.
/// </summary>
public class RecordingChatCompletionService : IChatCompletionService
{
    private readonly IChatCompletionService _inner;
    private readonly string _model;
    private readonly LlmRetryPolicy _retry;
    private readonly List<LlmCallRecord> _calls = new();
    private readonly object _lock = new();
    private readonly CancellationToken _stop;
    private volatile ModelKeyRefusedException? _refused;

    /// <summary>Wraps one run's chat service, retrying temporary errors and recording every call.</summary>
    /// <param name="stop">Cancelled when the run's owner cancels the run: from then on no new call is made or recorded.</param>
    /// <param name="retry">When to try a failed call again; when given, <paramref name="maxAttempts"/> and <paramref name="backoff"/> are not used.</param>
    public RecordingChatCompletionService(IChatCompletionService inner, string model, int maxAttempts = 4, Func<int, TimeSpan>? backoff = null,
        CancellationToken stop = default, LlmRetryPolicy? retry = null)
    {
        _stop = stop;
        _inner = inner;
        _model = model;
        _retry = retry ?? new LlmRetryPolicy { MaxAttempts = Math.Max(1, maxAttempts), Backoff = backoff ?? LlmRetryPolicy.DefaultBackoff };
    }

    public IReadOnlyDictionary<string, object?> Attributes => _inner.Attributes;

    public IReadOnlyList<LlmCallRecord> Calls
    {
        get { lock (_lock) return _calls.ToList(); }
    }

    /// <summary>The first 401 or 403 of the run; from then on no call reaches the model (issue #983).</summary>
    public ModelKeyRefusedException? KeyRefused => _refused;

    /// <summary>True when the run made model calls and every one of them failed.</summary>
    public bool AllCallsFailed { get { lock (_lock) return _calls.Count > 0 && _calls.All(c => c.Outcome != "ok"); } }

    public async Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, CancellationToken cancellationToken = default)
    {
        _stop.ThrowIfCancellationRequested(); // the safe point between two model calls
        if (_refused is { } refused) throw new ModelKeyRefusedException(refused.Status, refused.ExpiredOn);
        string prompt = string.Join("\n", chatHistory.Select(m => m.Content));
        var record = new LlmCallRecord
        {
            Stage = LlmStage.Name,
            StartedUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff UTC"),
            // With two models (StageRoutedChatService), the one this stage goes to; known before the call, so a failed call has it too.
            ModelRequested = (_inner as IStageModels)?.ModelFor(LlmStage.Name) ?? _model,
            Temperature = ReadTemperature(executionSettings),
            PromptSha256 = Sha256(prompt),
            PromptChars = prompt.Length,
        };
        var stopwatch = Stopwatch.StartNew();

        for (int attempt = 1; ; attempt++)
        {
            record.Attempts = attempt;
            try
            {
                var result = await _inner.GetChatMessageContentsAsync(chatHistory, executionSettings, kernel, cancellationToken).ConfigureAwait(false);
                string response = string.Join("\n", result.Select(r => r.Content));
                record.Outcome = "ok";
                record.ResponseSha256 = Sha256(response);
                record.ResponseChars = response.Length;
                record.ModelReported = result.FirstOrDefault()?.ModelId;
                record.Usage = ReadUsage(result.FirstOrDefault());
                record.ReasoningEffort = ReadReasoningEffort(result.FirstOrDefault());
                Finish(record, stopwatch);
                return result;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested && _retry.NextWait(ex, attempt) is { } wait)
            {
                await _retry.Delay(wait, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                record.Outcome = $"failed: {ex.GetType().Name}";
                Finish(record, stopwatch);
                _refused ??= ModelKeyRefusedException.From(ex);
                throw;
            }
        }
    }

    public IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, CancellationToken cancellationToken = default) =>
        _inner.GetStreamingChatMessageContentsAsync(chatHistory, executionSettings, kernel, cancellationToken);

    public RunSettingsRecord Summarize(string appVersion) => Summarize(Calls, _model, appVersion);

    /// <summary>The settings record of a list of calls, for a run whose calls were recorded over more than one start.</summary>
    public static RunSettingsRecord Summarize(IReadOnlyList<LlmCallRecord> calls, string model, string appVersion)
    {
        // The second screening is left out here: a model it alone used is the second screener's, not the fast model.
        string? fast = calls.Where(c => c.Stage != LlmOptions.SecondScreeningStage).Select(c => c.ModelRequested)
            .FirstOrDefault(m => !string.IsNullOrEmpty(m) && m != model);
        string firstScreener = calls.FirstOrDefault(c => c.Stage == "screening" && !string.IsNullOrEmpty(c.ModelRequested))?.ModelRequested ?? fast ?? model;
        var settings = new RunSettingsRecord
        {
            Model = model,
            FastModel = fast,
            SecondScreenerModel = calls.Where(c => c.Stage == LlmOptions.SecondScreeningStage).Select(c => c.ModelRequested)
                .FirstOrDefault(m => !string.IsNullOrEmpty(m) && m != firstScreener),
            AppVersion = appVersion,
            LlmCalls = calls.Count,
            LlmRetries = calls.Sum(c => Math.Max(0, c.Attempts - 1)),
            LlmFailures = calls.Count(c => c.Outcome != "ok"),
            // Sorted: screening and extraction run several calls at once, so the call order varies between
            // otherwise identical runs; the set of prompts does not.
            PromptSequenceSha256 = Sha256(string.Join("|", calls.Select(c => c.PromptSha256).OrderBy(h => h, StringComparer.Ordinal))),
        };
        foreach (var group in calls.Where(c => c.Temperature.HasValue).GroupBy(c => c.Stage))
            settings.StageTemperatures[group.Key] = group.First().Temperature!.Value;
        return settings;
    }

    /// <summary>429 (rate limit), 408, 5xx and network timeouts are worth retrying; everything else is not.</summary>
    public static bool IsTransient(Exception ex)
    {
        HttpStatusCode? status = ex switch
        {
            HttpOperationException hoe => hoe.StatusCode,
            System.Net.Http.HttpRequestException hre => hre.StatusCode,
            _ => null
        };
        if (status is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout) return true;
        if (status is { } s && (int)s >= 500) return true;
        if (status == null && ex is System.Net.Http.HttpRequestException or TaskCanceledException { InnerException: TimeoutException }) return true;
        return ex.InnerException != null && IsTransient(ex.InnerException);
    }

    public static string AppVersion =>
        typeof(RecordingChatCompletionService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(RecordingChatCompletionService).Assembly.GetName().Version?.ToString()
        ?? "unknown";

    private void Finish(LlmCallRecord record, Stopwatch stopwatch)
    {
        record.DurationMs = stopwatch.ElapsedMilliseconds;
        lock (_lock)
        {
            record.Sequence = _calls.Count + 1;
            _calls.Add(record);
        }
    }

    private static double? ReadTemperature(PromptExecutionSettings? settings)
    {
        if (settings == null) return null;
        // MistralAIPromptExecutionSettings.Temperature; read by name so this class does not depend on the connector type.
        var prop = settings.GetType().GetProperty("Temperature");
        return prop?.GetValue(settings) switch
        {
            double d => d,
            float f => f,
            _ => null
        };
    }

    private static string? ReadReasoningEffort(ChatMessageContent? content) =>
        content?.Metadata != null && content.Metadata.TryGetValue("ReasoningEffort", out var effort) ? effort as string : null;

    private static string? ReadUsage(ChatMessageContent? content)
    {
        if (content?.Metadata == null || !content.Metadata.TryGetValue("Usage", out var usage) || usage == null) return null;
        try { return JsonSerializer.Serialize(usage); } catch { return usage.ToString(); }
    }

    public static string Sha256(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}
