using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

/// <summary>
/// An exception nobody expected, thrown inside a call to /api/v1 or /mcp (issue #855). The site's own handler re-executes
/// to the HTML page /error/500; here the caller gets what every other error under the API is: a problem answer. The log
/// line holds the run id (when the address has one) and the exception's type, never its message, its stack or the request.
/// </summary>
internal static class ApiErrorHandler
{
    private static readonly Regex RunAddress = new(@"^/api/v1/reviews/(?<id>[0-9a-fA-F-]{36})(/|$)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Catches the exception itself rather than through UseExceptionHandler, because that middleware logs the exception
    /// with its message and stack before any handler of ours runs; this line must hold the type only.
    /// </summary>
    public static async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        try { await next(context); }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            return; // the caller left: nothing to answer and nothing worth a log line
        }
        catch (Exception exception)
        {
            var match = RunAddress.Match(context.Request.Path.Value ?? "");
            string runId = match.Success && Guid.TryParse(match.Groups["id"].Value, out var id) ? id.ToString() : "none";
            context.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("AuBtechReviewAgent.ApiErrors")
                .LogError("An API call failed unexpectedly. RunId={RunId} ExceptionType={ExceptionType}", runId, exception.GetType().FullName);
            if (context.Response.HasStarted) { context.Abort(); return; } // an answer cannot be replaced once it is sent
            context.Response.Headers.Clear(); // nothing is sent yet, so stale headers (length, type) go
            context.Response.Headers.CacheControl = "no-store";
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await ApiEndpoints.Problem(ApiProblems.Plain(500)).ExecuteAsync(context);
        }
    }
}
