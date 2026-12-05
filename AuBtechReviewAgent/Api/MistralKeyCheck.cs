using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

/// <summary>Asks Mistral whether a caller's key works, before a review takes a place in the line (issue #856).</summary>
public interface IMistralKeyCheck
{
    /// <summary>True only when Mistral itself refused the key. An answer that says nothing about the key (no answer, an error on Mistral's side) is false.</summary>
    Task<bool> IsRefusedAsync(string endpoint, string key, CancellationToken cancellationToken = default);
}

/// <summary>
/// The check against <c>GET {endpoint}/models</c>, which lists models and costs no tokens. Only a 401 or 403 refuses the key. A
/// timeout, a network error, a 429 or a 5xx from Mistral says nothing about the key, so the run starts as it did before the check:
/// a Mistral outage must not stop every start, and a run with a bad key still fails at its first model call. The answer is never
/// cached by key, and the key is sent in the one header and never logged or stored.
/// </summary>
public sealed class MistralKeyCheck(IHttpClientFactory clients, TimeSpan? timeout = null) : IMistralKeyCheck
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public async Task<bool> IsRefusedAsync(string endpoint, string key, CancellationToken cancellationToken = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout ?? Timeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint.TrimEnd('/') + "/models");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var response = await clients.CreateClient(nameof(MistralKeyCheck)).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            return response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}

/// <summary>
/// The same check on the start form (issue #983): runs af89469e and cdcc827d were started from the form with an expired
/// key, because only the API asked Mistral first. Only a key the reviewer typed is checked, and only against Mistral.
/// </summary>
public static class FormKeyCheck
{
    public const string Refused = "Mistral refused your key: it may have expired or been revoked. Check it in your Mistral account. No review was started, and none of your runs was used.";

    /// <summary><see cref="Refused"/> when Mistral refuses the reviewer's own key, otherwise null (no own key, a local model, or no answer from Mistral).</summary>
    public static async Task<string?> RefusalAsync(IMistralKeyCheck check, LlmOptions llm, UserApiKeys? keys, CancellationToken cancellationToken = default)
    {
        if (keys?.MistralApiKey is not { Length: > 0 } key || llm.IsOpenAICompatible) return null;
        return await check.IsRefusedAsync(LlmFactory.MistralEndpoint(llm), key, cancellationToken) ? Refused : null;
    }
}
