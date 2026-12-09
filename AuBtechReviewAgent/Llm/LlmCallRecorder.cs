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

// The record of every model call of a run (llm-calls.json) and what the run was produced with (the run ledger), so it can
// be described and repeated (AGENTS.md: every decision is on file). RecordingChatCompletionService wraps one run's chat
// service. It retries rate limits (429), 408, 5xx and network timeouts (LlmRetryPolicy: the server's Retry-After when it
// sends one, exponential backoff otherwise), so a busy moment does not break a run halfway, and records every call:
// stage, model, temperature, reasoning effort, duration, token usage and SHA-256 hashes of the prompt and the response.
// Prompts themselves are not stored (they hold whole paper excerpts), only their fingerprints. The model a call goes to
// (StageRoutedChatService) is known before the call, so a failed call has it too. The temperature is read by name, so
// this class does not depend on the connector's settings type; a call whose model refused a temperature records none,
// and TemperatureText then tells the methods text that the stage ran at the model's default (#1371).
//
// Once the run's owner cancels, no new call is made or recorded; the check sits between two model calls. The first 401
// or 403 of a run stops every later call (#983), and a run whose calls all failed is known as such. LlmStage labels the
// calls inside a using-block with a pipeline stage; LlmRecording makes the run's recorder current in its async flow, so
// services that ask a factory for a chat service (the multivocal module's steps) record into the run's file. In the
// settings record the second screening's model is left out of the fast model, and SecondScreenerModel is null, and then
// left out of the ledger, unless it differs from the first screening's (#777). PromptSequenceSha256 hashes the sorted
// prompt hashes: calls run several at once, so their order varies between otherwise identical runs; the set does not.
// RetryForm says how LlmJson sent a rejected answer back ("resend" or "edit", #1037); it is left out of a first call.
// EndedUtc is when the call returned or failed, retries included, in StartedUtc's format, so the two give the run's
// timeline (#1035, Runs/RunTimeline.cs); it is measured on the same clock as DurationMs and left out of older logs.
// Answers holds the text of the answers a run keeps (LlmAnswerLog.cs): every answer when keepAllAnswers is set (developer-
// token runs), and otherwise only those LlmJson rejected. UntestedProvider names a provider TraceableAI's own benchmarks
// did not run on (ModelProvider.Tested, decision 0024); it is left out for Mistral, so a Mistral run's files are as before.
public class LlmCallRecord
{
    public int Sequence { get; set; }
    public string Stage { get; set; } = "";
    public string StartedUtc { get; set; } = "";
    public long DurationMs { get; set; }
    public string ModelRequested { get; set; } = "";
    public string? ModelReported { get; set; }
    public double? Temperature { get; set; }
    public string? ReasoningEffort { get; set; }
    public int Attempts { get; set; }
    public string Outcome { get; set; } = "";
    public string PromptSha256 { get; set; } = "";
    public int PromptChars { get; set; }
    public string? ResponseSha256 { get; set; }
    public int ResponseChars { get; set; }
    public string? Usage { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? RetryForm { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? EndedUtc { get; set; }

    public const string TimeFormat = "yyyy-MM-dd HH:mm:ss.fff 'UTC'";
}

public class RunSettingsRecord
{
    public string Model { get; set; } = "";

    public string? FastModel { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SecondScreenerModel { get; set; }
    public string AppVersion { get; set; } = "";
    public Dictionary<string, double> StageTemperatures { get; set; } = new();
    public int LlmCalls { get; set; }
    public int LlmRetries { get; set; }
    public int LlmFailures { get; set; }

    public string PromptSequenceSha256 { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? UntestedProvider { get; set; }
}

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

public class RecordingChatCompletionService : IChatCompletionService
{
    private readonly IChatCompletionService _inner;
    private readonly string _model;
    private readonly LlmRetryPolicy _retry;
    private readonly List<LlmCallRecord> _calls = new();
    private readonly object _lock = new();
    private readonly CancellationToken _stop;
    private volatile ModelKeyRefusedException? _refused;

    public RecordingChatCompletionService(IChatCompletionService inner, string model, int maxAttempts = 4, Func<int, TimeSpan>? backoff = null,
        CancellationToken stop = default, LlmRetryPolicy? retry = null, bool keepAllAnswers = false)
    {
        Answers = new LlmAnswerLog(keepAllAnswers);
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

    public LlmAnswerLog Answers { get; }

    public ModelKeyRefusedException? KeyRefused => _refused;

    public bool AllCallsFailed { get { lock (_lock) return _calls.Count > 0 && _calls.All(c => c.Outcome != "ok"); } }

    public async Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, CancellationToken cancellationToken = default)
    {
        _stop.ThrowIfCancellationRequested();
        if (_refused is { } refused) throw new ModelKeyRefusedException(refused.Status, refused.ExpiredOn);
        string prompt = string.Join("\n", chatHistory.Select(m => m.Content));
        DateTime started = DateTime.UtcNow;
        var record = new LlmCallRecord
        {
            Stage = LlmStage.Name,
            StartedUtc = started.ToString(LlmCallRecord.TimeFormat, System.Globalization.CultureInfo.InvariantCulture),
            ModelRequested = (_inner as IStageModels)?.ModelFor(LlmStage.Name) ?? _model,
            Temperature = ReadTemperature(executionSettings),
            PromptSha256 = Sha256(prompt),
            PromptChars = prompt.Length,
            RetryForm = LlmRetryForm.Name,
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
                if (result.FirstOrDefault()?.Metadata?.ContainsKey("TemperatureOmitted") == true) record.Temperature = null;
                Finish(record, stopwatch, started);
                Answers.Answered(record.Stage, record.PromptSha256, record.ResponseSha256 ?? "", response);
                return result;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested && _retry.NextWait(ex, attempt) is { } wait)
            {
                await _retry.Delay(wait, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                record.Outcome = $"failed: {ex.GetType().Name}";
                Finish(record, stopwatch, started);
                _refused ??= ModelKeyRefusedException.From(ex);
                throw;
            }
        }
    }

    public IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, CancellationToken cancellationToken = default) =>
        _inner.GetStreamingChatMessageContentsAsync(chatHistory, executionSettings, kernel, cancellationToken);

    public RunSettingsRecord Summarize(string appVersion) => Summarize(Calls, _model, appVersion);

    public static string TemperatureText(IChatCompletionService chat, params string[] stages) =>
        chat is RecordingChatCompletionService recorded && recorded.Calls.Any(c => stages.Contains(c.Stage) && c.Outcome == "ok" && c.Temperature == null)
            ? MethodsSectionWriter.DefaultTemperature : MethodsSectionWriter.ZeroTemperature;

    public static RunSettingsRecord Summarize(IReadOnlyList<LlmCallRecord> calls, string model, string appVersion)
    {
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
            PromptSequenceSha256 = Sha256(string.Join("|", calls.Select(c => c.PromptSha256).OrderBy(h => h, StringComparer.Ordinal))),
        };
        foreach (var group in calls.Where(c => c.Temperature.HasValue).GroupBy(c => c.Stage))
            settings.StageTemperatures[group.Key] = group.First().Temperature!.Value;
        return settings;
    }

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

    private void Finish(LlmCallRecord record, Stopwatch stopwatch, DateTime started)
    {
        record.DurationMs = stopwatch.ElapsedMilliseconds;
        record.EndedUtc = started.AddMilliseconds(record.DurationMs).ToString(LlmCallRecord.TimeFormat, System.Globalization.CultureInfo.InvariantCulture);
        lock (_lock)
        {
            record.Sequence = _calls.Count + 1;
            _calls.Add(record);
        }
    }

    private static double? ReadTemperature(PromptExecutionSettings? settings)
    {
        if (settings == null) return null;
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
