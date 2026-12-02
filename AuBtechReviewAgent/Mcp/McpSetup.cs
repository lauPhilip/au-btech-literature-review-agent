using System;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace AuBtechReviewAgent;

/// <summary>
/// The MCP server (Model Context Protocol, official C# SDK) over Streamable HTTP at /mcp. ApiEndpoints registers and
/// maps it together with the REST API, so the same Api:Enabled switch turns both on and off.
/// </summary>
public static class McpSetup
{
    public const string Path = "/mcp";

    public static IServiceCollection AddReviewMcp(this IServiceCollection services)
    {
        // Stateless: every call stands on its own, so no session lives on the server between calls, and nothing
        // from one caller (their key least of all) is kept for the next.
        services.AddMcpServer()
            .WithHttpTransport(options => options.Stateless = true)
            .WithTools<ReviewMcpTools>();
        return services;
    }

    /// <summary>Whether a Content-Type header names JSON ("application/json", or "application/problem+json" and the like).</summary>
    internal static bool IsJson(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var type) && type.MediaType.Value is { } name && (type.Charset.Length == 0 || type.Encoding != null)
        && (name.Equals("application/json", StringComparison.OrdinalIgnoreCase) || name.EndsWith("+json", StringComparison.OrdinalIgnoreCase));

    public static WebApplication MapReviewMcp(this WebApplication app)
    {
        // A tool's answer can carry an edit key, and MCP answers stream; neither is compressed (BREACH).
        app.Use((context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(Path)) ResponseCompressionSetup.DoNotCompress(context);
            return next(context);
        });
        // The SDK reads a POST as JSON whatever it says, and throws (500) when the content type is not JSON or is missing.
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(Path) && HttpMethods.IsPost(context.Request.Method) && !IsJson(context.Request.ContentType))
            {
                await ApiEndpoints.Problem(ApiProblems.NotJson()).ExecuteAsync(context);
                return;
            }
            try { await next(context); }
            catch (JsonException) when (!context.Response.HasStarted)
            {
                // The SDK throws, and the server would answer 500, when a call's own parameters do not fit their type.
                await ApiEndpoints.Problem(ApiProblems.BadCall()).ExecuteAsync(context);
            }
        });
        app.MapMcp(Path);
        return app;
    }
}
