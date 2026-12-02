using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace AuBtechReviewAgent;

/// <summary>
/// Whether the REST API and the MCP server are on (Api:Enabled, read once in Program.cs). The documentation page
/// at <see cref="DocsPath"/> follows it: with the switch off the page answers 404 and no page links to it.
/// </summary>
public sealed record ApiSwitch(bool Enabled)
{
    public const string DocsPath = "/docs/api";
    public const string DocsLabel = "API and MCP";

    /// <summary>Registers the switch, and with the API on points the OpenAPI description at the documentation page.</summary>
    public static void Register(IServiceCollection services, bool enabled)
    {
        services.AddSingleton(new ApiSwitch(enabled));
        if (!enabled) return;
        // The description is made per request, so the link carries the address the reader came on (or Site:PublicUrl).
        services.Configure<OpenApiOptions>("v1", options => options.AddDocumentTransformer((document, context, _) =>
        {
            var services = context.ApplicationServices;
            var request = services.GetService<IHttpContextAccessor>()?.HttpContext?.Request;
            string baseUrl = SiteSeo.BaseUrl(services.GetRequiredService<IConfiguration>(), request);
            document.Info.Description = "Start a systematic review with your own Mistral key, follow it, read the report and cancel it. " +
                "Examples, errors and the MCP setup are on the documentation page.";
            document.ExternalDocs = new OpenApiExternalDocs
            {
                Description = "How to use the API and the MCP server",
                Url = new Uri(baseUrl + DocsPath, baseUrl.Length > 0 ? UriKind.Absolute : UriKind.Relative),
            };
            AddMcpPath(document);
            return Task.CompletedTask;
        }));
    }

    /// <summary>
    /// Lists the MCP address with the two answers a client of it must expect that the MCP protocol does not describe: a 403
    /// problem for a foreign Origin header (issue #853) and a 500 problem for an unexpected exception (issue #855).
    /// </summary>
    private static void AddMcpPath(OpenApiDocument document)
    {
        OpenApiResponse Problem(string description) => new()
        {
            Description = description,
            Content = new Dictionary<string, OpenApiMediaType> { ["application/problem+json"] = new() },
        };
        var operation = new OpenApiOperation
        {
            Summary = "The MCP server (Model Context Protocol over Streamable HTTP); see the documentation page for its tools.",
            Responses = new OpenApiResponses
            {
                ["403"] = Problem("The request carries an Origin header that is not the site's own or listed in Mcp:AllowedOrigins."),
                ["500"] = Problem("An unexpected error. The answer holds no details."),
            },
        };
        document.Paths ??= new OpenApiPaths();
        document.Paths[McpSetup.Path] = new OpenApiPathItem { Operations = new Dictionary<HttpMethod, OpenApiOperation> { [HttpMethod.Post] = operation } };
    }
}
