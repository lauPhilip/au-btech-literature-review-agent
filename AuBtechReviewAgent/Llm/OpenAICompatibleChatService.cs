using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

#pragma warning disable SKEXP0070
using Microsoft.SemanticKernel.Connectors.MistralAI;

namespace AuBtechReviewAgent;

// A minimal chat client for OpenAI-compatible servers, including the Mistral API itself. It only needs what the review
// uses: one user prompt in, one text answer out, with temperature and JSON mode; it never streams, so a streaming call
// gets the whole message as one chunk. The engine writes its settings as MistralAIPromptExecutionSettings; temperature,
// top_p and response_format are read from those, so no prompt code has to know which provider is behind it. top_p is
// always sent (1 by default), as the Semantic Kernel connector did: Mistral answers 400 "top_p must be 1 when using greedy
// sampling" to temperature 0 without it, and every decision runs at 0. The reasoning_effort sent is the one stageEfforts
// names for the call's stage (LlmStage.Name, #1036), or the default. A model that rejects an effort is asked again without
// it, and that effort is left out from then on; the effort actually sent goes into the metadata for the call log. The
// same holds for top_p and temperature (#1120): OpenAI's reasoning models and some Gemini models refuse them, so a 400 or
// 422 that names a field the request sent drops it for this client and asks again, top_p first so temperature 0 is kept
// where the model allows it. A call without its temperature says so in the metadata, and the call log records none.
// The server's Retry-After (429, 503) is attached to the error for the retry in RecordingChatCompletionService. Only the
// "message" or "detail" of a JSON error body, cut to 200 characters, goes into the log and the ledger, so a page of HTML
// never lands there; a body that is not JSON gives its start, on one line. A reasoning model's answer is a list of
// chunks; only the "text" chunks are the answer, so the thinking is never passed on and a JSON object in the model's
// reasoning can never be read as its answer. The default HttpClient waits ten minutes, as local models can be slow. The
// static helpers are public for unit tests.
public class OpenAICompatibleChatService : IChatCompletionService
{
    private readonly HttpClient _http;
    private readonly string _model;
    private readonly Uri _endpoint;
    private readonly string _apiKey;
    private readonly string _reasoningEffort;
    private readonly IReadOnlyDictionary<string, string> _stageEfforts;
    private readonly ConcurrentDictionary<string, bool> _rejected = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _omitted = new(StringComparer.Ordinal);

    public OpenAICompatibleChatService(string baseUrl, string model, string apiKey = "", HttpClient? http = null, string reasoningEffort = "",
        IReadOnlyDictionary<string, string>? stageEfforts = null)
    {
        if (!Uri.TryCreate(baseUrl.TrimEnd('/') + "/chat/completions", UriKind.Absolute, out var endpoint))
            throw new ArgumentException($"Llm:BaseUrl '{baseUrl}' is not a valid URL.");
        _endpoint = endpoint;
        _model = model;
        _apiKey = apiKey;
        _reasoningEffort = reasoningEffort?.Trim() ?? "";
        _stageEfforts = stageEfforts ?? new Dictionary<string, string>();
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
    }

    public IReadOnlyDictionary<string, object?> Attributes { get; } = new Dictionary<string, object?>();

    public async Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, CancellationToken cancellationToken = default)
    {
        string json;
        string sentEffort;
        while (true)
        {
            string effort = EffortFor(LlmStage.Name);
            sentEffort = effort;
            string body = BuildRequestBody(_model, chatHistory, executionSettings, effort, _omitted.Keys);
            using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            if (!string.IsNullOrWhiteSpace(_apiKey)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

            using var response = await _http.SendAsync(request, cancellationToken);
            json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.IsSuccessStatusCode) break;
            if (effort.Length > 0 && RejectsReasoningEffort(response.StatusCode, json))
            {
                _rejected[effort] = true;
                continue;
            }
            if (RejectedSamplingField(response.StatusCode, json, body) is { } field)
            {
                _omitted[field] = true;
                continue;
            }
            var error = new HttpOperationException(response.StatusCode, json, $"The model server answered {(int)response.StatusCode}{ErrorDetail(json)}.", null);
            if (LlmRetryPolicy.Parse(response.Headers.RetryAfter, DateTimeOffset.UtcNow) is { } retryAfter)
                error.Data[LlmRetryPolicy.RetryAfterKey] = retryAfter;
            throw error;
        }

        var (text, model, usage) = ParseResponse(json);
        var content = new ChatMessageContent(AuthorRole.Assistant, text) { ModelId = model ?? _model };
        var metadata = new Dictionary<string, object?> { ["ReasoningEffort"] = sentEffort.Length > 0 ? sentEffort : null };
        if (_omitted.ContainsKey("temperature")) metadata["TemperatureOmitted"] = true;
        if (usage != null) metadata["Usage"] = usage;
        content.Metadata = metadata;
        return new[] { content };
    }

    private string EffortFor(string stage)
    {
        string effort = _stageEfforts.TryGetValue(stage, out var e) && !string.IsNullOrWhiteSpace(e) ? e.Trim().ToLowerInvariant() : _reasoningEffort;
        return _rejected.ContainsKey(effort) ? "" : effort;
    }

    public async IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var all = await GetChatMessageContentsAsync(chatHistory, executionSettings, kernel, cancellationToken);
        foreach (var m in all) yield return new StreamingChatMessageContent(m.Role, m.Content) { ModelId = m.ModelId };
    }

    public static string BuildRequestBody(string model, ChatHistory history, PromptExecutionSettings? settings, string reasoningEffort = "",
        IEnumerable<string>? omit = null)
    {
        var messages = new JsonArray();
        foreach (var m in history)
            messages.Add(new JsonObject { ["role"] = m.Role.Label, ["content"] = m.Content ?? "" });

        var body = new JsonObject { ["model"] = model, ["messages"] = messages, ["stream"] = false };
        if (settings is MistralAIPromptExecutionSettings mistral && mistral.Temperature is double t) body["temperature"] = t;
        else if (settings?.ExtensionData?.TryGetValue("temperature", out var temp) == true && temp is double t2) body["temperature"] = t2;
        if (settings is MistralAIPromptExecutionSettings withTopP)
            body["top_p"] = withTopP.TopP;

        if (settings?.ExtensionData?.ContainsKey("response_format") == true)
            body["response_format"] = new JsonObject { ["type"] = "json_object" };
        if (!string.IsNullOrWhiteSpace(reasoningEffort)) body["reasoning_effort"] = reasoningEffort.Trim();
        foreach (var field in omit ?? Array.Empty<string>()) body.Remove(field);
        return body.ToJsonString();
    }

    public static string ErrorDetail(string body)
    {
        string? text = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("message", out var m)) text = m.ValueKind == JsonValueKind.String ? m.GetString() : m.GetRawText();
                else if (root.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.Object && e.TryGetProperty("message", out var em) && em.ValueKind == JsonValueKind.String) text = em.GetString();
                else if (root.TryGetProperty("detail", out var d)) text = d.ValueKind == JsonValueKind.String ? d.GetString() : d.GetRawText();
            }
        }
        catch (JsonException)
        {
            text = null;
        }
        if (!string.IsNullOrWhiteSpace(text))
        {
            text = text.Replace('\r', ' ').Replace('\n', ' ').Trim().TrimEnd('.');
            return ": " + (text.Length > 200 ? text[..200] + "..." : text);
        }
        string raw = (body ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        return raw.Length == 0 ? " with an empty answer" : ": " + (raw.Length > 200 ? raw[..200] + "..." : raw);
    }

    public static bool RejectsReasoningEffort(System.Net.HttpStatusCode status, string body) =>
        (status is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.UnprocessableEntity) &&
        (body ?? "").Contains("reasoning_effort", StringComparison.OrdinalIgnoreCase);

    public static readonly IReadOnlyList<string> DroppableFields = new[] { "top_p", "temperature" };

    public static string? RejectedSamplingField(System.Net.HttpStatusCode status, string responseBody, string requestBody)
    {
        if (status is not (System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.UnprocessableEntity)) return null;
        return DroppableFields.FirstOrDefault(f => (responseBody ?? "").Contains(f, StringComparison.OrdinalIgnoreCase)
            && requestBody.Contains("\"" + f + "\":", StringComparison.Ordinal));
    }

    public static (string Text, string? Model, string? Usage) ParseResponse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string text = "";
        if (root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0
            && choices[0].TryGetProperty("message", out var msg) && msg.TryGetProperty("content", out var c))
            text = ContentText(c);
        string? model = root.TryGetProperty("model", out var mEl) && mEl.ValueKind == JsonValueKind.String ? mEl.GetString() : null;
        string? usage = root.TryGetProperty("usage", out var u) ? u.GetRawText() : null;
        return (text, model, usage);
    }

    public static string ContentText(JsonElement content)
    {
        if (content.ValueKind == JsonValueKind.String) return content.GetString() ?? "";
        if (content.ValueKind != JsonValueKind.Array) return "";
        var text = new StringBuilder();
        foreach (var chunk in content.EnumerateArray())
        {
            if (chunk.ValueKind == JsonValueKind.String) { text.Append(chunk.GetString()); continue; }
            if (chunk.ValueKind != JsonValueKind.Object) continue;
            string type = chunk.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "text";
            if (!type.Equals("text", StringComparison.OrdinalIgnoreCase)) continue;
            if (chunk.TryGetProperty("text", out var value) && value.ValueKind == JsonValueKind.String) text.Append(value.GetString());
        }
        return text.ToString();
    }
}
