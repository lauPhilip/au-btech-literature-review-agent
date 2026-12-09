using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// Asks the model provider whether a caller's key works, before a review takes a place in the line (issue #856). The
// check lists the provider's models, which costs no tokens: GET {endpoint}/models with the key as a bearer token, or
// Claude's GET /v1/models with x-api-key (#1366). Only a 401 or 403 refuses the key, and a 400 from Gemini, which is how
// Gemini answers a key it does not know. A timeout, a network error, a 429 or a 5xx says nothing about the key, so the
// run starts as it did before the check: an outage must not stop every start, and a run with a bad key still fails at
// its first model call. The answer is never cached by key, and the key is sent in the one header and never logged or
// stored. The call without a provider asks Mistral,
// the default (#1388 renamed this from MistralKeyCheck once it asked every provider).
//
// FormKeyCheck is the same check on the start form (issue #983): runs af89469e and cdcc827d were started from the form
// with an expired key, because only the API asked first. Only a key the reviewer typed is checked, and only against the
// provider it was given for (ModelChoice); with no own key or a local model there is no refusal, and a provider the
// server does not offer, or another provider chosen with no key, is refused with ModelChoice's reason before anything
// is asked. A key for the visitor's own local model server is not checked (#1403).
public interface IModelKeyCheck
{
    Task<bool> IsRefusedAsync(string endpoint, string key, CancellationToken cancellationToken = default);

    Task<bool> IsRefusedAsync(ModelProvider provider, string endpoint, string key, CancellationToken cancellationToken = default) =>
        IsRefusedAsync(endpoint, key, cancellationToken);
}

public sealed class ModelKeyCheck(IHttpClientFactory clients, TimeSpan? timeout = null) : IModelKeyCheck
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public const string AnthropicVersion = "2023-06-01";

    public Task<bool> IsRefusedAsync(string endpoint, string key, CancellationToken cancellationToken = default) =>
        IsRefusedAsync(ModelProvider.Mistral, endpoint, key, cancellationToken);

    public async Task<bool> IsRefusedAsync(ModelProvider provider, string endpoint, string key, CancellationToken cancellationToken = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout ?? Timeout);
        try
        {
            bool claude = provider == ModelProvider.Anthropic;
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint.TrimEnd('/') + (claude ? "/v1/models" : "/models"));
            if (claude)
            {
                request.Headers.Add("x-api-key", key);
                request.Headers.Add("anthropic-version", AnthropicVersion);
            }
            else request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var response = await clients.CreateClient(nameof(ModelKeyCheck)).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            return response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                || (provider == ModelProvider.Gemini && response.StatusCode == HttpStatusCode.BadRequest);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}

public static class FormKeyCheck
{
    public static readonly string Refused = RefusedBy(ModelProvider.Mistral);

    public static string RefusedBy(ModelProvider provider) =>
        $"{provider.Name} refused your key: it may have expired or been revoked. Check it in your {provider.Name} account. No review was started, and none of your runs was used.";

    public static async Task<string?> RefusalAsync(IModelKeyCheck check, LlmOptions llm, UserApiKeys? keys, CancellationToken cancellationToken = default)
    {
        if (keys == null || llm.IsOpenAICompatible) return null;
        var choice = ModelChoice.For(llm, "", null, keys);
        if (choice.Refused) return choice.Refusal;
        if (!keys.HasModelKey || !choice.Provider.IsHosted) return null;
        return await check.IsRefusedAsync(choice.Provider, LlmFactory.Endpoint(choice.Options), choice.Key, cancellationToken) ? RefusedBy(choice.Provider) : null;
    }
}
