using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// Settings of the open scholarly sources ("OpenSources" in appsettings.json) and the HTTP plumbing they share.
// ContactEmail is sent to OpenAlex, Crossref and Unpaywall (the "polite pool"; Unpaywall requires it). The Semantic
// Scholar key is optional. Since February 2026 OpenAlex expects a key: without one the daily budget is tiny and shared,
// so most queries get 429; it is a secret, kept in user-secrets or the server's configuration. ChainingPerPaper,
// SeedStudies (0 switches the seed step off) and SeedChainingPerDirection size citation chaining.
// OpenSourceHttp has one HttpClient and makes up to five attempts on 429 and 5xx, honouring Retry-After and otherwise
// waiting 3, 6, 12 and 24 seconds: Semantic Scholar's shared pool often refuses the first request of a burst, and a longer
// wait gets through. A server that asks for more than MaxRetryWait (OpenAlex once the day's budget is used) is not asked
// again. Every request is timed and recorded in SourceStatus for the dashboard and /health.
public class OpenSourcesOptions
{
    public string ContactEmail { get; set; } = "";

    public string SemanticScholarApiKey { get; set; } = "";

    public string OpenAlexApiKey { get; set; } = "";

    public int ChainingPerPaper { get; set; } = 5;

    public int SeedStudies { get; set; } = 10;

    public int SeedChainingPerDirection { get; set; } = 20;
}

public static class OpenSourceHttp
{
    public const string UserAgent = "TraceableAI/1.0 (+https://github.com/lauPhilip/au-btech-literature-review-agent)";

    public static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }

    public static readonly TimeSpan MaxRetryWait = TimeSpan.FromSeconds(30);

    public static async Task<string> GetStringAsync(string url, IDictionary<string, string>? headers = null, Func<int, TimeSpan>? backoff = null, int maxAttempts = 5, HttpClient? client = null)
    {
        client ??= Client;
        backoff ??= attempt => TimeSpan.FromSeconds(3 * Math.Pow(2, attempt - 1));
        string host = new Uri(url).Host;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (headers != null) foreach (var h in headers) request.Headers.TryAddWithoutValidation(h.Key, h.Value);

            HttpResponseMessage response;
            try { response = await client.SendAsync(request); }
            catch (TaskCanceledException)
            {
                SourceStatus.Record(host, null, clock.Elapsed, timedOut: true);
                throw;
            }
            catch (HttpRequestException)
            {
                SourceStatus.Record(host, null, clock.Elapsed, unreachable: true);
                throw;
            }
            using (response)
            {
                if (response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    SourceStatus.Record(host, response.StatusCode, clock.Elapsed, retries: attempt - 1);
                    return body;
                }

                bool transient = response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;
                TimeSpan? asked = AskedWait(response);
                bool waitTooLong = asked is { } a && a > MaxRetryWait;
                if (!transient || attempt >= maxAttempts || waitTooLong)
                {
                    if (transient) SourceStatus.Record(host, response.StatusCode, clock.Elapsed, retries: attempt - 1);
                    string why = waitTooLong ? $" and asked to wait {Math.Ceiling(asked!.Value.TotalMinutes)} min, longer than a run waits" : "";
                    throw new HttpRequestException($"{host} answered {(int)response.StatusCode} {response.ReasonPhrase}{why}", null, response.StatusCode);
                }

                TimeSpan wait = asked ?? backoff(attempt);
                await Task.Delay(wait > MaxRetryWait ? MaxRetryWait : wait);
            }
        }
    }

    public static TimeSpan? AskedWait(HttpResponseMessage response)
    {
        var retry = response.Headers.RetryAfter;
        if (retry?.Delta is { } delta) return delta;
        if (retry?.Date is { } date) return date - DateTimeOffset.UtcNow;
        return null;
    }

    public static string WithMailto(string url, string? email) =>
        string.IsNullOrWhiteSpace(email) ? url : $"{url}{(url.Contains('?') ? "&" : "?")}mailto={Uri.EscapeDataString(email.Trim())}";
}
