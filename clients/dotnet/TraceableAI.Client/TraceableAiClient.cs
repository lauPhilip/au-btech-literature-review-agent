using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TraceableAI.Client;

/// <summary>The routes the client calls, all under /api/v1. A test checks each one against clients/openapi/v1.json.</summary>
public static class ApiRoutes
{
    public const string Version = "v1";
    public const string Reviews = "/api/v1/reviews";
    public const string Plan = "/api/v1/reviews/plan";
    public const string Review = "/api/v1/reviews/{id}";
    public const string Report = "/api/v1/reviews/{id}/report";
    public const string Evidence = "/api/v1/reviews/{id}/evidence";
    public const string Citations = "/api/v1/reviews/{id}/citations";
    public const string Reframe = "/api/v1/reviews/{id}/reframe";

    /// <summary>Every method and address template the client uses.</summary>
    public static readonly IReadOnlyList<(string Method, string Template)> All = new[]
    {
        ("POST", Reviews), ("POST", Plan), ("GET", Review), ("DELETE", Review), ("GET", Report), ("GET", Evidence), ("GET", Citations),
        ("POST", Reframe),
    };
}

/// <summary>How <see cref="TraceableAiClient.WaitUntilDoneAsync"/> polls.</summary>
public sealed record WaitOptions
{
    /// <summary>The wait between two looks at the status. A review takes minutes, so the default is gentle.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Called with every status that was read, such as to show the step to a user.</summary>
    public Action<ReviewStatus>? OnProgress { get; init; }
}

/// <summary>
/// A client of the TraceableAI API (/api/v1) for a site's SERVER. Never use it in a browser, a mobile app or any code the
/// user can read: every start carries the caller's own Mistral key, which the API reads from the X-Mistral-Key header, and
/// the API has no CORS on purpose, so a browser call would expose that key.
/// </summary>
public sealed class TraceableAiClient : IDisposable
{
    public const string DefaultAddress = "https://au-btech-literature-review-agent.dk/";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly ApiKeys _keys;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly Uri _address;

    /// <summary>Creates a client for the hosted API that sends the caller's own keys.</summary>
    /// <param name="keys">The caller's own keys; the Mistral key is required.</param>
    /// <param name="address">The site's address; the hosted site when left out. A client given in <paramref name="http"/> keeps its own BaseAddress when this is left out.</param>
    /// <param name="http">An HttpClient to use, such as one made by IHttpClientFactory; the client does not dispose it.</param>
    public TraceableAiClient(ApiKeys keys, Uri? address = null, HttpClient? http = null)
    {
        if (string.IsNullOrWhiteSpace(keys?.Mistral)) throw new ArgumentException("Your own Mistral key is required: the API never uses the server's.", nameof(keys));
        _keys = keys;
        _ownsHttp = http == null;
        _http = http ?? new HttpClient();
        _address = address ?? _http.BaseAddress ?? new Uri(DefaultAddress);
        // Every start carries a key, so plain http is for localhost only.
        if (_address.Scheme != Uri.UriSchemeHttps && !(_address.Scheme == Uri.UriSchemeHttp && _address.IsLoopback))
            throw new ArgumentException("The address must be https, because every start carries a key. Plain http is allowed for localhost only.", nameof(address));
    }

    /// <summary>Starts a review. Keep the edit key from the answer: it is the only way to cancel the review.</summary>
    public Task<ReviewStarted> StartAsync(StartReviewRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<ReviewStarted>(HttpMethod.Post, ApiRoutes.Reviews, request, WithKeys, cancellationToken);

    /// <summary>Starts the next version of a finished living review with its edit key; the update repeats that version's own search.</summary>
    public Task<ReviewStarted> UpdateLivingReviewAsync(Guid id, string editKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(editKey)) throw new ArgumentException("The edit key came back when the review started.", nameof(editKey));
        return SendAsync<ReviewStarted>(HttpMethod.Post, ApiRoutes.Reviews, new StartReviewRequest { UpdatesRun = id },
            request => { WithKeys(request); request.Headers.Add("X-Edit-Key", editKey); }, cancellationToken);
    }

    /// <summary>What a start would do, with nothing started. The Mistral key is needed but not used.</summary>
    public Task<ReviewPlan> PlanAsync(StartReviewRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<ReviewPlan>(HttpMethod.Post, ApiRoutes.Plan, request, WithKeys, cancellationToken);

    public Task<ReviewStatus> GetStatusAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<ReviewStatus>(HttpMethod.Get, Fill(ApiRoutes.Review, id), null, null, cancellationToken);

    /// <summary>
    /// Reads the status until the review is Complete, Failed or Cancelled and returns that status; a Failed review is returned, not thrown.
    /// A 429 waits for the time its Retry-After names and goes on. Cancel the token to stop waiting (the review itself keeps running).
    /// </summary>
    public async Task<ReviewStatus> WaitUntilDoneAsync(Guid id, WaitOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new WaitOptions();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var delay = options.PollInterval;
            try
            {
                var status = await GetStatusAsync(id, cancellationToken);
                options.OnProgress?.Invoke(status);
                if (status.IsFinished) return status;
            }
            catch (TraceableAiException tooMany) when (tooMany.Status == 429)
            {
                delay = tooMany.RetryAfter ?? options.PollInterval;
            }
            await Task.Delay(delay, cancellationToken);
        }
    }

    /// <summary>The finished report as data. A review that is not complete answers 409.</summary>
    public Task<ReviewReport> GetReportAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<ReviewReport>(HttpMethod.Get, Fill(ApiRoutes.Report, id), null, null, cancellationToken);

    /// <summary>Each included study's extracted values and the verbatim quotes behind them.</summary>
    public Task<ReviewEvidence> GetEvidenceAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<ReviewEvidence>(HttpMethod.Get, Fill(ApiRoutes.Evidence, id), null, null, cancellationToken);

    /// <summary>Every cited sentence with its verdict, reason and quote.</summary>
    public Task<ReviewCitations> GetCitationsAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<ReviewCitations>(HttpMethod.Get, Fill(ApiRoutes.Citations, id), null, null, cancellationToken);

    /// <summary>Asks a queued or running review to stop. It ends as Cancelled at its next safe point.</summary>
    public Task<ReviewCancelled> CancelAsync(Guid id, string editKey, string? reason = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(editKey)) throw new ArgumentException("The edit key came back when the review started.", nameof(editKey));
        string path = Fill(ApiRoutes.Review, id) + (string.IsNullOrWhiteSpace(reason) ? "" : "?reason=" + Uri.EscapeDataString(reason));
        return SendAsync<ReviewCancelled>(HttpMethod.Delete, path, null, request => request.Headers.Add("X-Edit-Key", editKey), cancellationToken);
    }

    /// <summary>Answers a review paused for too few studies (<see cref="ReviewReframe.Waiting"/>): continue with the studies
    /// found when <paramref name="query"/> is null, or stop it so a new review can search with the query (send it as
    /// SearchWords, with this id as ReframesRun).</summary>
    public Task<ReframeAnswered> AnswerReframeAsync(Guid id, string editKey, string? query = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(editKey)) throw new ArgumentException("The edit key came back when the review started.", nameof(editKey));
        object body = string.IsNullOrWhiteSpace(query) ? new { @continue = true } : new { query };
        return SendAsync<ReframeAnswered>(HttpMethod.Post, Fill(ApiRoutes.Reframe, id), body, request => request.Headers.Add("X-Edit-Key", editKey), cancellationToken);
    }

    /// <summary>Downloads a file of a finished review from the address its status names (<see cref="ReviewStatus.Downloads"/>).</summary>
    public Task<ReviewFile> GetFileAsync(ReviewDownloads downloads, DownloadKind kind, CancellationToken cancellationToken = default) =>
        GetFileAsync(kind switch
        {
            DownloadKind.Archive => downloads.Archive,
            DownloadKind.BibTex => downloads.BibTex,
            DownloadKind.Ris => downloads.Ris,
            DownloadKind.ScreenedRis => downloads.ScreenedRis,
            _ => downloads.Protocol,
        }, cancellationToken);

    /// <summary>
    /// Downloads one of the addresses of a status's downloads. Only its path is used, and only a path under /api/workspace/, asked
    /// of the address this client was made for, so an address from outside can never send the client somewhere else.
    /// </summary>
    public async Task<ReviewFile> GetFileAsync(string address, CancellationToken cancellationToken = default)
    {
        string path = Uri.TryCreate(address, UriKind.Absolute, out var absolute) ? absolute.AbsolutePath : (address ?? "");
        if (!path.StartsWith("/api/workspace/", StringComparison.Ordinal) || path.Contains("..", StringComparison.Ordinal) || path.Contains('?'))
            throw new ArgumentException("Use an address from the review's downloads.", nameof(address));
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_address, path));
        using var response = await _http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) throw await TraceableAiException.FromAsync(response, cancellationToken);
        string? name = response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"');
        return new ReviewFile(await response.Content.ReadAsByteArrayAsync(cancellationToken), response.Content.Headers.ContentType?.MediaType, name);
    }

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }

    private static string Fill(string template, Guid id) => template.Replace("{id}", id.ToString("D"), StringComparison.Ordinal);

    private void WithKeys(HttpRequestMessage request)
    {
        request.Headers.Add("X-Mistral-Key", _keys.Mistral);
        if (!string.IsNullOrWhiteSpace(_keys.Elsevier)) request.Headers.Add("X-Elsevier-Key", _keys.Elsevier);
        if (!string.IsNullOrWhiteSpace(_keys.Ieee)) request.Headers.Add("X-Ieee-Key", _keys.Ieee);
        if (!string.IsNullOrWhiteSpace(_keys.SemanticScholar)) request.Headers.Add("X-Semantic-Scholar-Key", _keys.SemanticScholar);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, Action<HttpRequestMessage>? headers, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, new Uri(_address, path));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (body != null) request.Content = JsonContent.Create(body, body.GetType(), options: Json);
        headers?.Invoke(request);
        using var response = await _http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) throw await TraceableAiException.FromAsync(response, cancellationToken);
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken)
                ?? throw new TraceableAiException((int)response.StatusCode, "The answer was empty", "The server answered without a body.");
        }
        catch (JsonException)
        {
            throw new TraceableAiException((int)response.StatusCode, "The answer was not what the client expects",
                "The server did not answer in the shape of /api/v1. Check the address, and that the client and the server are on the same API version.");
        }
    }
}

/// <summary>
/// Every error of the API as one exception: the RFC 9457 problem the server sent, with its status, title and detail, and the lists
/// that go with some of them. <see cref="Errors"/> lists a 400's fields, <see cref="Flags"/> a 422's phrases, <see cref="Stage"/>
/// a 409's stage and <see cref="RetryAfter"/> a 429's or 503's wait. It never holds a key.
/// </summary>
public sealed class TraceableAiException : Exception
{
    public int Status { get; }
    public string Title { get; }
    public string? Detail { get; }
    public IReadOnlyList<string> Errors { get; }
    public IReadOnlyList<string> Flags { get; }
    public string? Stage { get; }
    public TimeSpan? RetryAfter { get; }

    public TraceableAiException(int status, string title, string? detail = null, IReadOnlyList<string>? errors = null,
        IReadOnlyList<string>? flags = null, string? stage = null, TimeSpan? retryAfter = null)
        : base(string.IsNullOrWhiteSpace(detail) ? $"{title} ({status})" : $"{title} ({status}): {detail}")
    {
        Status = status;
        Title = title;
        Detail = detail;
        Errors = errors ?? Array.Empty<string>();
        Flags = flags ?? Array.Empty<string>();
        Stage = stage;
        RetryAfter = retryAfter;
    }

    internal static async Task<TraceableAiException> FromAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        int status = (int)response.StatusCode;
        var wait = response.Headers.RetryAfter is { } header ? header.Delta ?? (header.Date is { } date ? date - DateTimeOffset.UtcNow : null) : null;
        string title = string.IsNullOrEmpty(response.ReasonPhrase) ? ((HttpStatusCode)status).ToString() : response.ReasonPhrase;
        string? detail = null, stage = null;
        IReadOnlyList<string>? errors = null, flags = null;
        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String) title = t.GetString()!;
                if (root.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String) detail = d.GetString();
                if (root.TryGetProperty("stage", out var s) && s.ValueKind == JsonValueKind.String) stage = s.GetString();
                errors = Strings(root, "errors");
                flags = Strings(root, "flags");
                if (wait == null && root.TryGetProperty("retryAfterSeconds", out var r) && r.TryGetInt32(out int seconds)) wait = TimeSpan.FromSeconds(seconds);
            }
        }
        catch (JsonException)
        {
            // A proxy's page, not a problem: the status and its reason phrase are all there is to say.
        }
        return new TraceableAiException(status, title, detail, errors, flags, stage, wait is { } w && w > TimeSpan.Zero ? w : null);
    }

    private static IReadOnlyList<string>? Strings(JsonElement root, string name) =>
        root.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList()
            : null;
}
