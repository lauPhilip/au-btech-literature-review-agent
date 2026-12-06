using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// An exception nobody expected, thrown inside a call to /api/v1 or /mcp (issue #855). The site's own handler re-executes
// to the HTML page /error/500; here the caller gets what every other error under the API is: a problem answer. The
// exception is caught here rather than through UseExceptionHandler, because that middleware logs the exception with its
// message and stack before any handler of ours runs. The log line holds the run id (when the address has one) and the
// exception's type, never its message, its stack or the request. A caller that left gets no answer and no log line. An
// answer that has started cannot be replaced, so the call is aborted; otherwise the stale headers go before the 500.
internal static class ApiErrorHandler
{
    private static readonly Regex RunAddress = new(@"^/api/v1/reviews/(?<id>[0-9a-fA-F-]{36})(/|$)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        try { await next(context); }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            var match = RunAddress.Match(context.Request.Path.Value ?? "");
            string runId = match.Success && Guid.TryParse(match.Groups["id"].Value, out var id) ? id.ToString() : "none";
            context.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("AuBtechReviewAgent.ApiErrors")
                .LogError("An API call failed unexpectedly. RunId={RunId} ExceptionType={ExceptionType}", runId, exception.GetType().FullName);
            if (context.Response.HasStarted) { context.Abort(); return; }
            context.Response.Headers.Clear();
            context.Response.Headers.CacheControl = "no-store";
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await ApiEndpoints.Problem(ApiProblems.Plain(500)).ExecuteAsync(context);
        }
    }
}
