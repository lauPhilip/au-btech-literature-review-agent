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

// The REST API under /api/v1: its services, its call limits, its routes and the OpenAPI description at OpenApiPath.
// Program.cs calls AddReviewApi and MapReviewApi only when Api:Enabled is on. With the switch off, HideReviewApi makes
// every API address answer a plain 404, because another route could match the path by its shape and answer 405; so the
// API cannot be told from nothing. AddReviewApiCore is what a start needs: the key fingerprint, the key check and
// ReviewApi. The embedded widget (Web/EmbedSetup.cs) uses it with the API off, and the start form uses the key check
// alone (issue #983). The description covers the API's own routes only, not the site's downloads or health check.
//
// Call limits: every call to the API, the MCP server or the description counts once per client address and once per
// Mistral key, CallsPerMinute each. A counter is named by an HMAC, never the key or the address itself, with
// Limits:HmacSecret when set so every instance names it alike (Web/LimitSecret.cs). The counters are shared across
// instances when ConnectionStrings:Runs is set. The site's own limiter (SiteRateLimits) comes first and lets the API's
// addresses through. A refusal keeps its Retry-After and log line, and is answered as a 429 problem with no-store,
// because the limiter answers before the branch that sets no-store; a long run of calls with one key reaches it (#862).
//
// Answers: no answer of the API or MCP is cached, because answers carry an edit key or a run's live state. An error the
// framework answers with no body (a wrong method, a refused content type, an unknown address) and an unexpected
// exception (ApiErrorHandler, #855) get a problem answer like every other error, and the description lists 500 and 429
// for every operation. The start's answer holds the edit key, so it is never compressed (BREACH; ResponseCompressionSetup).
// The body is read here, up to MaxBodyBytes, so a body that is too large or not JSON gets a plain answer too. The caller's
// keys are cleaned as the form cleans them. A blank copy of X-Edit-Key is left out, so " " and "" count as no key (401),
// not a wrong one (403), whether or not a client or proxy drops an empty header line. The plan route is the dry run:
// the same body as a start, answered without a run, a file or a model call. X-Dev-Token carries the developer token
// (issue #1135) to ReviewApi, which alone decides whether it is valid; it is read from the header only, never a URL.
// The model key (#1366) is X-Model-Key with its provider in X-Model-Provider (Mistral when left out), or X-Mistral-Key as
// before, which always means Mistral; X-Model-Key wins when both are sent. A developer-token call may name a provider
// with no key, to run on the server's key for it. The per-key call limit counts whichever model key was sent.
public static class ApiEndpoints
{
    public const string MistralKeyHeader = "X-Mistral-Key";
    public const string ModelKeyHeader = "X-Model-Key";
    public const string ModelProviderHeader = "X-Model-Provider";
    public const string ElsevierKeyHeader = "X-Elsevier-Key";
    public const string IeeeKeyHeader = "X-Ieee-Key";
    public const string ScholarKeyHeader = "X-Semantic-Scholar-Key";
    public const string EditKeyHeader = "X-Edit-Key";
    public const string DevTokenHeader = "X-Dev-Token";

    public const int CallsPerMinute = 120;

    public const int MaxBodyBytes = 64 * 1024;

    public const string OpenApiPath = "/openapi/v1.json";

    private static bool IsApiPath(PathString path) =>
        path.StartsWithSegments("/api/v1", StringComparison.OrdinalIgnoreCase) || path.StartsWithSegments("/mcp", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/openapi", StringComparison.OrdinalIgnoreCase);

    public static IServiceCollection AddReviewApiCore(this IServiceCollection services)
    {
        services.TryAddSingleton(sp => new ApiKeyFingerprint(LimitSecret.FromConfiguration(sp.GetRequiredService<IConfiguration>())));
        AddModelKeyCheck(services);
        services.TryAddSingleton<ReviewApi>();
        return services;
    }

    public static IServiceCollection AddModelKeyCheck(this IServiceCollection services)
    {
        services.AddHttpClient(nameof(ModelKeyCheck));
        services.TryAddSingleton<IModelKeyCheck, ModelKeyCheck>();
        return services;
    }

    public static IServiceCollection AddReviewApi(this IServiceCollection services)
    {
        services.AddReviewApiCore();
        services.AddReviewMcp();
        services.AddOpenApi(options => options.ShouldInclude = description =>
            description.RelativePath?.StartsWith("api/v1/", StringComparison.OrdinalIgnoreCase) == true);
        services.AddOptions<RateLimiterOptions>().Configure<ApiKeyFingerprint, IServiceProvider>((options, fingerprint, services) =>
        {
            var store = services.GetService<ILimitStore>();
            var apiLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(context => IsApiPath(context.Request.Path)
                    ? PerMinute(store, AddressPartition(fingerprint, context.Connection.RemoteIpAddress))
                    : RateLimitPartition.GetNoLimiter("site")),
                PartitionedRateLimiter.Create<HttpContext, string>(context =>
                {
                    string key = ModelKeyFrom(context.Request).Key;
                    return IsApiPath(context.Request.Path) && key.Length > 0
                        ? PerMinute(store, "key:" + fingerprint.Of(key))
                        : RateLimitPartition.GetNoLimiter("site");
                }));
            options.GlobalLimiter = options.GlobalLimiter is { } site ? PartitionedRateLimiter.CreateChained(site, apiLimiter) : apiLimiter;
            var siteRejected = options.OnRejected;
            options.OnRejected = async (context, cancellationToken) =>
            {
                if (siteRejected != null) await siteRejected(context, cancellationToken);
                if (!IsApiPath(context.HttpContext.Request.Path)) return;
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                await Problem(ApiProblems.TooManyCalls()).ExecuteAsync(context.HttpContext);
            };
        });
        return services;
    }

    public static string AddressPartition(ApiKeyFingerprint fingerprint, System.Net.IPAddress? address) =>
        "address:" + fingerprint.OfAddress(RunQuotaService.NormalizeClientAddress(address));

    private static RateLimitPartition<string> PerMinute(ILimitStore? store, string partition) =>
        SharedLimits.FixedWindow(store, partition, CallsPerMinute, TimeSpan.FromMinutes(1));

    public static WebApplication MapReviewApi(this WebApplication app)
    {
        var configuration = app.Configuration;
        app.UseWhen(context => context.Request.Path.StartsWithSegments("/api/v1", StringComparison.OrdinalIgnoreCase)
            || context.Request.Path.StartsWithSegments(McpSetup.Path, StringComparison.OrdinalIgnoreCase),
            branch => branch.Use((context, next) => { context.Response.Headers.CacheControl = "no-store"; return next(context); })
                .Use(ApiErrorHandler.InvokeAsync)
                .UseStatusCodePages(context => Problem(ApiProblems.Plain(context.HttpContext.Response.StatusCode)).ExecuteAsync(context.HttpContext)));
        var api = app.MapGroup("/api/v1");
        api.WithMetadata(new Microsoft.AspNetCore.Http.ProducesResponseTypeMetadata(StatusCodes.Status500InternalServerError, typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), new[] { "application/problem+json" }));
        api.WithMetadata(new Microsoft.AspNetCore.Http.ProducesResponseTypeMetadata(StatusCodes.Status429TooManyRequests, typeof(Microsoft.AspNetCore.Mvc.ProblemDetails), new[] { "application/problem+json" }));
        api.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });

        api.MapPost("/reviews", async (HttpContext context, ReviewApi reviews) =>
        {
            ResponseCompressionSetup.DoNotCompress(context);
            var (body, problem) = await ReadBodyAsync<StartReviewBody>(context.Request);
            if (problem != null) return Problem(problem);
            var result = await reviews.StartAsync(body, KeysFrom(context.Request),
                RunQuotaService.NormalizeClientAddress(context.Connection.RemoteIpAddress), SiteSeo.BaseUrl(configuration, context.Request), EditKeyFrom(context.Request));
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

        api.MapPost("/reviews/plan", async (HttpContext context, ReviewApi reviews) =>
        {
            var (body, problem) = await ReadBodyAsync<StartReviewBody>(context.Request);
            if (problem != null) return Problem(problem);
            var result = await reviews.PlanAsync(body, KeysFrom(context.Request), RunQuotaService.NormalizeClientAddress(context.Connection.RemoteIpAddress), context.RequestAborted);
            if (result.Problem?.Extensions?.TryGetValue("retryAfterSeconds", out var seconds) == true)
                context.Response.Headers.RetryAfter = seconds?.ToString();
            return ToResult(result);
        })
            .WithName("PlanReview").WithSummary("Check a review's fields before starting it: the protocol, the search strings, the input check and the databases and keys, with nothing started. With countMatches, each search string's matches per database. Needs X-Mistral-Key, which is not used.")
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

        api.MapPost("/reviews/{id:guid}/reframe", async (Guid id, HttpContext context, ReviewApi reviews) =>
        {
            var (body, problem) = await ReadBodyAsync<ReframeAnswerBody>(context.Request);
            if (problem != null) return Problem(problem);
            var result = reviews.AnswerReframe(id, EditKeyFrom(context.Request), body, SiteSeo.BaseUrl(configuration, context.Request));
            return result.Problem != null ? Problem(result.Problem) : Results.Accepted(result.Value!.Links.Status, result.Value);
        })
            .WithName("AnswerReframe").WithSummary("Answer a review paused for too few studies, with its edit key (X-Edit-Key): continue, or a new search phrase that stops it so a new review can search again.")
            .Accepts<ReframeAnswerBody>("application/json")
            .Produces<ReframeAnswered>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status415UnsupportedMediaType);

        app.MapOpenApi();
        app.MapReviewMcp();

        return app;
    }

    public static WebApplication HideReviewApi(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            if (IsApiPath(context.Request.Path)) { context.Response.StatusCode = StatusCodes.Status404NotFound; return; }
            await next(context);
        });
        return app;
    }

    public static ApiCallerKeys? KeysFrom(HttpRequest request)
    {
        string Read(string header) => KeyCleaner.SanitizeApiKey(request.Headers[header].ToString());
        var (model, provider) = ModelKeyFrom(request);
        string devToken = request.Headers[DevTokenHeader].ToString().Trim();
        return model.Length == 0 && devToken.Length == 0 ? null
            : new ApiCallerKeys(model, Read(ElsevierKeyHeader), Read(IeeeKeyHeader), Read(ScholarKeyHeader), devToken, provider);
    }

    public static (string Key, string Provider) ModelKeyFrom(HttpRequest request)
    {
        string model = KeyCleaner.SanitizeApiKey(request.Headers[ModelKeyHeader].ToString());
        string named = request.Headers[ModelProviderHeader].ToString().Trim();
        if (model.Length > 0) return (model, named);
        string mistral = KeyCleaner.SanitizeApiKey(request.Headers[MistralKeyHeader].ToString());
        return mistral.Length > 0 ? (mistral, ModelProvider.Mistral.Name) : ("", named);
    }

    public static string EditKeyFrom(HttpRequest request) =>
        string.Join(",", request.Headers[EditKeyHeader].Select(v => v?.Trim() ?? "").Where(v => v.Length > 0));

    internal static IResult ToResult<T>(ApiResult<T> result) => result.Problem != null ? Problem(result.Problem) : Results.Ok(result.Value);

    internal static IResult Problem(ApiProblem problem) =>
        Results.Problem(problem.Detail, statusCode: problem.Status, title: problem.Title,
            extensions: problem.Extensions?.ToDictionary(e => e.Key, e => e.Value));

    private static async Task<(T? Body, ApiProblem? Problem)> ReadBodyAsync<T>(HttpRequest request) where T : class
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
            return (await JsonSerializer.DeserializeAsync<T>(buffer, JsonSerializerOptions.Web), null);
        }
        catch (JsonException)
        {
            return (null, ApiProblems.Invalid("The body is not valid JSON, or a field has the wrong type.", Array.Empty<string>()));
        }
    }

    private static ApiProblem TooLarge() =>
        ApiProblems.Invalid($"The body is larger than {MaxBodyBytes / 1024} KB. The review's fields fit in far less.", Array.Empty<string>());
}
