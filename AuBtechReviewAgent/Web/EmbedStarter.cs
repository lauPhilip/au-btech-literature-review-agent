using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace AuBtechReviewAgent;

/// <summary>What the widget's start came to: a started review, text that reads like instructions (to ask once), or a refusal in plain words.</summary>
public sealed record EmbedStart(ReviewStarted? Started, string Title = "", IReadOnlyList<string>? Reasons = null, IReadOnlyList<string>? Flags = null);

/// <summary>
/// Starts a review for the widget on /embed/review (issue #843). It goes through <see cref="ReviewApi"/>, the start that
/// the REST API, MCP and the New review form share their input guard, run line and limits with. The widget is bring-your-own-key:
/// without the visitor's own Mistral key nothing starts, no free run is offered and the server's key is never used (ReviewApi
/// refuses a start without a key, and a request that carries a key never falls back to the server's).
/// </summary>
public sealed class EmbedStarter(IServiceProvider services, ActionLimiter actions)
{
    public async Task<EmbedStart> StartAsync(string query, string inclusion, string objective, string apiKey, bool acceptFlagged, string clientAddress, string baseUrl)
    {
        string key = SecurityUtility.SanitizeApiKey(apiKey);
        if (key.Length == 0)
            return Refused("The review cannot start", "Paste your own Mistral API key. This form has no free runs and does not use a key of the server.");
        if (!actions.TryTake(ActionLimiter.StartReview, clientAddress, out string tooMany)) return Refused("The review cannot start", tooMany);

        var reviews = services.GetService<ReviewApi>();
        if (reviews == null) return Refused("The review cannot start", "This form is not switched on here.");
        var body = new StartReviewBody { SearchWords = query, Inclusion = inclusion, Objective = objective, AcceptFlaggedInput = acceptFlagged };
        var result = await reviews.StartAsync(body, new ApiCallerKeys(key), clientAddress, baseUrl);
        if (result.Problem is not { } problem) return new EmbedStart(result.Value);
        if (problem.Extensions?.GetValueOrDefault("flags") is IReadOnlyList<string> flags) return new EmbedStart(null, Flags: flags);
        if (problem.Extensions?.GetValueOrDefault("errors") is IReadOnlyList<string> fields && fields.Count > 0) return Refused("Some fields need a change", fields.ToArray());
        // ReviewApi's own words for a key speak of a header; this form has a field.
        if (problem.Status == 401) return Refused("Mistral did not accept the key", "Check the key in your Mistral account and paste it again. No review was started.");
        return Refused(problem.Title, problem.Detail);
    }

    /// <summary>
    /// Stops the widget's run (#925) through <see cref="ReviewApi.Cancel"/>, the API's cancel, which checks the edit key
    /// again in <see cref="PrismaReviewEngine.CancelRun"/> and writes the reason to the ledger. False when it could not.
    /// </summary>
    public bool Cancel(Guid runId, string? editKey, string? reason, string baseUrl)
    {
        var reviews = services.GetService<ReviewApi>();
        return reviews != null && reviews.Cancel(runId, editKey, reason, baseUrl).Problem == null;
    }

    private static EmbedStart Refused(string title, params string[] reasons) => new(null, title, reasons);
}
