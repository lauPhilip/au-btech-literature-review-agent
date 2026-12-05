using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AuBtechReviewAgent;

/// <summary>
/// The REST API under /api/v1: its services, its call limits and its routes. Program.cs calls
/// <see cref="AddReviewApi"/> and <see cref="MapReviewApi"/> only when Api:Enabled is on, so with the switch off
/// none of these addresses exists and each answers 404.
/// </summary>
public static class ApiEndpoints
{
    public const string MistralKeyHeader = "X-Mistral-Key";
    public const string ElsevierKeyHeader = "X-Elsevier-Key";
    public const string IeeeKeyHeader = "X-Ieee-Key";
    public const string ScholarKeyHeader = "X-Semantic-Scholar-Key";
    public const string EditKeyHeader = "X-Edit-Key";

    /// <summary>Calls per minute per client address, and per key, on every API and MCP address.</summary>
    public const int CallsPerMinute = 120;

    /// <summary>The largest request body a review start may have; the form's fields together are far smaller.</summary>
    public const int MaxBodyBytes = 64 * 1024;

    /// <summary>Where the OpenAPI description of the API is served (Microsoft.AspNetCore.OpenApi's default address).</summary>
    public const string OpenApiPath = "/openapi/v1.json";

    private static bool IsApiPath(PathString path) =>
        path.StartsWithSegments("/api/v1", StringComparison.OrdinalIgnoreCase) || path.StartsWithSegments("/mcp", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/openapi", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What starting a review through <see cref="ReviewApi"/> needs: the key fingerprint, the key check and the class itself.
    /// The embedded widget (Web/EmbedSetup.cs) uses it with the API switched off, and AddReviewApi adds it to the rest.
    /// </summary>
    public static IServiceCollection AddReviewApiCore(this IServiceCollection services)
    {
        // Limits:HmacSecret when set, so every instance names a key's or an address's counter alike (Web/LimitSecret.cs).
        services.TryAddSingleton(sp => new ApiKeyFingerprint(LimitSecret.FromConfiguration(sp.GetRequiredService<IConfiguration>())));
        AddMistralKeyCheck(services);
        services.TryAddSingleton<ReviewApi>();
        return services;
    }

    /// <summary>The key check alone: the start form uses it with the API switched off too (issue #983).</summary>
    public static IServiceCollection AddMistralKeyCheck(this IServiceCollection services)
    {
        services.AddHttpClient(nameof(MistralKeyCheck));
        services.TryAddSingleton<IMistralKeyCheck, MistralKeyCheck>();
        return services;
    }

    public static IServiceCollection AddReviewApi(this IServiceCollection services)
    {
        services.AddReviewApiCore();
        services.AddReviewMcp();
        // The description covers the API's own routes only, not the site's downloads or health check.
        services.AddOpenApi(options => options.ShouldInclude = description =>
            description.RelativePath?.StartsWith("api/v1/", StringComparison.OrdinalIgnoreCase) == true);
        // Every call counts once per client address and once per key (an HMAC, never the key itself). The
        // limiter only looks at the API's own addresses; the site and its downloads keep their own limits.
        services.AddOptions<RateLimiterOptions>().Configure<ApiKeyFingerprint, IServiceProvider>((options, fingerprint, services) =>
        {
            var store = services.GetService<ILimitStore>(); // shared across instances when ConnectionStrings:Runs is set
            var apiLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(context => IsApiPath(context.Request.Path)
                    ? PerMinute(store, AddressPartition(fingerprint, context.Connection.RemoteIpAddress))
                    : RateLimitPartition.GetNoLimiter("site")),
                PartitionedRateLimiter.Create<HttpContext, string>(context =>
                {
                    string key = SecurityUtility.SanitizeApiKey(context.Request.Headers[MistralKeyHeader].ToString());
                    return IsApiPath(context.Request.Path) && key.Length > 0
                        ? PerMinute(store, "key:" + fingerprint.Of(key))
                        : RateLimitPartition.GetNoLimiter("site");
                }));
            // The site's own limiter (SiteRateLimits) comes first; it lets the API's addresses through to this one.
            options.GlobalLimiter = options.GlobalLimiter is { } site ? PartitionedRateLimiter.CreateChained(site, apiLimiter) : apiLimiter;
            var siteRejected = options.OnRejected;
            options.OnRejected = async (context, cancellationToken) =>
            {
                if (siteRejected != null) await siteRejected(context, cancellationToken); // Retry-After and the log line
                if (!IsApiPath(context.HttpContext.Request.Path)) return;
                // The limiter answers before the branch that sets no-store (MapReviewApi), so this answer needs it here.
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                await Problem(ApiProblems.TooManyCalls()).ExecuteAsync(context.HttpContext);
            };
        });
        return services;
    }

    /// <summary>The counter name for a client address: an HMAC, so the plain address is not held in the limiter's memory.</summary>
    public static string AddressPartition(ApiKeyFingerprint fingerprint, System.Net.IPAddress? address) =>
        "address:" + fingerprint.OfAddress(RunQuotaService.NormalizeClientAddress(address));

    private static RateLimitPartition<string> PerMinute(ILimitStore? store, string partition) =>
        SharedLimits.FixedWindow(store, partition, CallsPerMinute, TimeSpan.FromMinutes(1));

    public static WebApplication MapReviewApi(this WebApplication app)
    {
        var configuration = app.Configuration;
        // An error that the framework answers with no body (a wrong method, a content type the route refuses, an unknown
        // address) and an unexpected exception get a problem answer like every other error here, and no answer of the API or MCP is cached. The site's own addresses keep their answers.
        app.UseWhen(context => context.Request.Path.StartsWithSegments("/api/v1", StringComparison.OrdinalIgnoreCase)
            || context.Request.Path.StartsWithSegments(McpSetup.Path, StringComparison.OrdinalIgnoreCase),
            branch => branch.Use((context, next) => { context.Response.Headers.CacheControl = "no-store"; return next(context); })
                .Use(ApiErrorHandler.InvokeAsync) // an exception is a 500 problem, not the HTML page (#855)
                .UseStatusCodePages(context => Problem(ApiProblems.Plain(context.HttpContext.Response.StatusCode)).ExecuteAsync(context.HttpContext)));
        var api = app.MapGroup("/api/v1");
        // An unexpected exception is a 500 problem on every address (ApiErrorHandler), so the description says so once, here.
        api.WithMetadata(new Microsoft.AspNetCore.Http.ProducesResponseTypeMetadata(StatusCodes.Status500InternalServerError, typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), new[] { "application/problem+json" }));
        // The call limit of an address and of a key (AddReviewApi) answers every address of the API alike, so every operation
        // may answer 429 as a problem; a long run of calls with one key reaches it (#862).
        api.WithMetadata(new Microsoft.AspNetCore.Http.ProducesResponseTypeMetadata(StatusCodes.Status429TooManyRequests, typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), new[] { "application/problem+json" }));
        // Answers carry an edit key or a run's live state: no cache may keep them.
        api.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });

        api.MapPost("/reviews", async (HttpContext context, ReviewApi reviews) =>
        {
            // The answer holds the edit key, so it is never compressed (BREACH; see ResponseCompressionSetup).
            ResponseCompressionSetup.DoNotCompress(context);
            var (body, problem) = await ReadBodyAsync(context.Request);
            if (problem != null) return Problem(problem);
            var result = await reviews.StartAsync(body, KeysFrom(context.Request),
                RunQuotaService.NormalizeClientAddress(context.Connection.RemoteIpAddress), SiteSeo.BaseUrl(configuration, context.Request));
            if (result.Problem != null)
            {
                if (result.Problem.Extensions?.TryGetValue("retryAfterSeconds", out var seconds) == true)
                    context.Response.Headers.RetryAfter = seconds?.ToString();
                return Problem(result.Problem);
            }
            return Results.Accepted(result.Value!.Links.Status, result.Value);
        })
            .WithName("StartReview").WithSummary("Start a systematic review with your own Mistral key (X-Mistral-Key).")
            .Accepts<StartReviewBody>("application/json")
            .Produces<ReviewStarted>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType).ProducesProblem(StatusCodes.Status422UnprocessableEntity).ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        // The dry run: the same body as the start, answered without a run, a file or a model call.
        api.MapPost("/reviews/plan", async (HttpContext context, ReviewApi reviews) =>
        {
            var (body, problem) = await ReadBodyAsync(context.Request);
            if (problem != null) return Problem(problem);
            var result = reviews.Plan(body, KeysFrom(context.Request), RunQuotaService.NormalizeClientAddress(context.Connection.RemoteIpAddress));
            if (result.Problem?.Extensions?.TryGetValue("retryAfterSeconds", out var seconds) == true)
                context.Response.Headers.RetryAfter = seconds?.ToString();
            return ToResult(result);
        })
            .WithName("PlanReview").WithSummary("Check a review's fields before starting it: the protocol, the search strings, the input check and the databases and keys, with nothing started. Needs X-Mistral-Key, which is not used.")
            .Accepts<StartReviewBody>("application/json")
            .Produces<ApiReviewPlan>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType).ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        api.MapGet("/reviews/{id:guid}", (Guid id, HttpContext context, ReviewApi reviews) =>
            ToResult(reviews.Status(id, SiteSeo.BaseUrl(configuration, context.Request))))
            .WithName("GetReviewStatus").WithSummary("Where a review stands: its stage, the step of seven and its counts.")
            .Produces<ReviewStatus>().ProducesProblem(StatusCodes.Status404NotFound);

        api.MapGet("/reviews/{id:guid}/report", (Guid id, ReviewApi reviews) => ToResult(reviews.Report(id)))
            .WithName("GetReviewReport").WithDescription(ApiTextFlags.Notice).WithSummary("The finished report as data: sections, every citation with its verdict and quote, references and PRISMA counts.")
            .Produces<ApiReviewReport>().ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        api.MapGet("/reviews/{id:guid}/evidence", (Guid id, ReviewApi reviews) => ToResult(reviews.Evidence(id)))
            .WithName("GetReviewEvidence").WithDescription(ApiTextFlags.Notice).WithSummary("The included studies with their extracted values and the verbatim quotes behind them.")
            .Produces<ApiReviewEvidence>().ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        api.MapGet("/reviews/{id:guid}/citations", (Guid id, ReviewApi reviews) => ToResult(reviews.Citations(id)))
            .WithName("GetReviewCitations").WithDescription(ApiTextFlags.Notice).WithSummary("Every cited sentence of the report with its verdict, reason and quote.")
            .Produces<ApiReviewCitations>().ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        api.MapDelete("/reviews/{id:guid}", (Guid id, string? reason, HttpContext context, ReviewApi reviews) =>
        {
            var result = reviews.Cancel(id, EditKeyFrom(context.Request), reason,
                SiteSeo.BaseUrl(configuration, context.Request));
            return result.Problem != null ? Problem(result.Problem) : Results.Accepted(result.Value!.Links.Status, result.Value);
        })
            .WithName("CancelReview").WithSummary("Cancel a queued or running review with its edit key (X-Edit-Key), and an optional reason.")
            .Produces<ReviewCancelled>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        app.MapOpenApi(); // at OpenApiPath
        app.MapReviewMcp();

        return app;
    }

    /// <summary>
    /// With the switch off nothing is mapped, but another route can still match the path by its shape and answer 405
    /// to a POST. This makes every API address answer a plain 404 instead, so the API cannot be told from nothing.
    /// </summary>
    public static WebApplication HideReviewApi(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            if (IsApiPath(context.Request.Path)) { context.Response.StatusCode = StatusCodes.Status404NotFound; return; }
            await next(context);
        });
        return app;
    }

    /// <summary>The caller's keys from the headers, cleaned as the form cleans them; null without a Mistral key.</summary>
    public static ApiCallerKeys? KeysFrom(HttpRequest request)
    {
        string Read(string header) => SecurityUtility.SanitizeApiKey(request.Headers[header].ToString());
        string mistral = Read(MistralKeyHeader);
        return mistral.Length == 0 ? null : new ApiCallerKeys(mistral, Read(ElsevierKeyHeader), Read(IeeeKeyHeader), Read(ScholarKeyHeader));
    }

    /// <summary>
    /// The edit key from its header. A blank copy of the header is left out, so the answer does not depend on whether a
    /// client or proxy drops an empty header line: " " and "" together count as no key (401), not as a wrong one (403).
    /// </summary>
    public static string EditKeyFrom(HttpRequest request) =>
        string.Join(",", request.Headers[EditKeyHeader].Select(v => v?.Trim() ?? "").Where(v => v.Length > 0));

    internal static IResult ToResult<T>(ApiResult<T> result) => result.Problem != null ? Problem(result.Problem) : Results.Ok(result.Value);

    internal static IResult Problem(ApiProblem problem) =>
        Results.Problem(problem.Detail, statusCode: problem.Status, title: problem.Title,
            extensions: problem.Extensions?.ToDictionary(e => e.Key, e => e.Value));

    /// <summary>Reads the JSON body itself, so a body that is too large or not JSON gets a plain answer too.</summary>
    private static async Task<(StartReviewBody? Body, ApiProblem? Problem)> ReadBodyAsync(HttpRequest request)
    {
        if (request.ContentLength > MaxBodyBytes) return (null, TooLarge());
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await request.Body.ReadAsync(chunk)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes) return (null, TooLarge());
            buffer.Write(chunk, 0, read);
        }
        if (buffer.Length == 0) return (null, null);
        try
        {
            buffer.Position = 0;
            return (await JsonSerializer.DeserializeAsync<StartReviewBody>(buffer, JsonSerializerOptions.Web), null);
        }
        catch (JsonException)
        {
            return (null, ApiProblems.Invalid("The body is not valid JSON, or a field has the wrong type.", Array.Empty<string>()));
        }
    }

    private static ApiProblem TooLarge() =>
        ApiProblems.Invalid($"The body is larger than {MaxBodyBytes / 1024} KB. The review's fields fit in far less.", Array.Empty<string>());
}
