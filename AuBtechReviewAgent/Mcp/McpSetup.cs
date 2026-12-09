using System;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace AuBtechReviewAgent;

// The MCP server (Model Context Protocol, official C# SDK) over Streamable HTTP at /mcp. ApiEndpoints registers and maps
// it together with the REST API, so the same Api:Enabled switch turns both on and off. It is stateless: every call stands
// on its own, so no session lives on the server between calls, and nothing from one caller (their key least of all) is
// kept for the next. Three guards run before the SDK. A request whose Origin is not the site's own (SiteSeo.BaseUrl) or
// one listed in Mcp:AllowedOrigins (none by default) is refused, following the transport guidance against DNS rebinding;
// no Origin passes, as a server-side client sends none, while "null" or a second Origin is refused. Answers are never
// compressed (BREACH), since a tool's answer can carry an edit key. A POST that is not JSON is a problem, not a 500,
// because the SDK reads every POST as JSON and throws; so is a call whose own parameters do not fit their type. The
// server introduces itself as TraceableAI with the version /health gives, not the assembly's code name (#1278). The
// living review's tools (LivingMcpTools) are listed only while the living card opens, as the API page lists its fields.
public static class McpSetup
{
    public const string Path = "/mcp";

    public const string ServerName = "TraceableAI";

    public static IServiceCollection AddReviewMcp(this IServiceCollection services)
    {
        services.AddMcpServer(options => options.ServerInfo = new() { Name = ServerName, Version = ToolVersion.Number(ToolVersion.Current) })
            .WithHttpTransport(options => options.Stateless = true)
            .WithTools<ReviewMcpTools>().WithTools<LivingMcpTools>()
            .WithRequestFilters(filters => filters.AddListToolsFilter(next => async (context, cancellationToken) =>
            {
                var result = await next(context, cancellationToken);
                if (!LivingOpens(context.Services))
                    result.Tools = result.Tools.Where(t => !LivingMcpTools.Names.Contains(t.Name)).ToList();
                return result;
            }))
            .WithResources<ReviewMcpResources>().WithPrompts<ReviewMcpPrompts>();
        return services;
    }

    private static bool LivingOpens(IServiceProvider? services) =>
        services?.GetService<PrismaReviewEngine>()?.Modules.Shows(LivingProfile.Key) == true;

    internal static bool IsJson(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var type) && type.MediaType.Value is { } name && (type.Charset.Length == 0 || type.Encoding != null)
        && (name.Equals("application/json", StringComparison.OrdinalIgnoreCase) || name.EndsWith("+json", StringComparison.OrdinalIgnoreCase));

    internal static string? OriginOf(string? address)
    {
        if (string.IsNullOrWhiteSpace(address) || !Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
        return uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant();
    }

    internal static bool OriginAllowed(HttpRequest request, IConfiguration configuration)
    {
        var values = request.Headers.Origin;
        if (values.Count == 0) return true;
        if (values.Count > 1) return false;
        string? origin = OriginOf(values[0]);
        if (origin == null) return false;
        if (origin == OriginOf(SiteSeo.BaseUrl(configuration, request))) return true;
        var listed = configuration.GetSection("Mcp:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
        return listed.Select(OriginOf).Contains(origin);
    }

    public static WebApplication MapReviewMcp(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(Path) && !OriginAllowed(context.Request, app.Configuration))
            {
                await ApiEndpoints.Problem(ApiProblems.ForeignOrigin()).ExecuteAsync(context);
                return;
            }
            await next(context);
        });
        app.Use((context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(Path)) ResponseCompressionSetup.DoNotCompress(context);
            return next(context);
        });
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
                await ApiEndpoints.Problem(ApiProblems.BadCall()).ExecuteAsync(context);
            }
        });
        app.MapMcp(Path);
        return app;
    }
}
