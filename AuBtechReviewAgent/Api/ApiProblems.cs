using System;
using System.Collections.Generic;

namespace AuBtechReviewAgent;

// Every problem the API can answer with, in plain English, sent as RFC 9457 problem details. Busy is 503 when the line is
// full, and 429 when this address already has its share of runs running and waiting. Plain is the answer for an error
// that has no body of its own, such as a wrong method or an unknown address. Titles and details are part of the answers.
// A Mistral key keeps the answers it always had; a key for another provider (#1366) is named by its provider.
public static class ApiProblems
{
    public static ApiProblem MissingKey() => new(401, "Your own Mistral key is missing",
        "Send your own Mistral API key in the X-Mistral-Key header, or another provider's key in X-Model-Key with its name in X-Model-Provider. The API never uses the server's key, and it does not keep yours.");

    public static ApiProblem KeyRefused() => KeyRefused(ModelProvider.Mistral);

    public static ApiProblem KeyRefused(ModelProvider provider) => provider == ModelProvider.Mistral
        ? new(401, "The Mistral key was refused",
            "Mistral did not accept the key in X-Mistral-Key. Check the key in your Mistral account. No review was started, and no place in the line was taken.")
        : new(401, $"The {provider.Name} key was refused",
            $"{provider.Name} did not accept the key in X-Model-Key. Check the key in your {provider.Name} account. No review was started, and no place in the line was taken.");

    public static ApiProblem ProviderRefused(string reason) => new(400, "The model provider cannot be used", reason + " No review was started.");

    public static ApiProblem NoMistral() => new(503, "The API needs Mistral",
        "This server runs its own model, so a review through the API could not use your key. Start the review on the website instead.");

    public static ApiProblem Invalid(string detail, IReadOnlyList<string> errors) => new(400, "The review cannot start", detail,
        new Dictionary<string, object?> { ["errors"] = errors });

    public static ApiProblem Flagged(IReadOnlyList<string> flags) => new(422, "Some fields read like instructions to the model",
        "The fields are only ever used as data, but the form asks once before such a run. Send \"acceptFlaggedInput\": true to start it anyway; the phrases are then written to the protocol.",
        new Dictionary<string, object?> { ["flags"] = flags });

    public static ApiProblem TooMany(TimeSpan wait) => new(429, "Too many reviews started",
        $"This key or this address has started as many reviews as it may this hour. Try again {RunQuotaService.ResetText(wait)}.",
        new Dictionary<string, object?> { ["retryAfterSeconds"] = (int)Math.Ceiling(wait.TotalSeconds) });

    public static ApiProblem Busy(RunAdmission refusal) => refusal.Busy
        ? new(503, "The tool is busy", refusal.Refusal ?? "Too many reviews are waiting. Try again later.",
            new Dictionary<string, object?> { ["retryAfterSeconds"] = (int)Math.Ceiling((refusal.RetryAfter ?? TimeSpan.FromMinutes(15)).TotalSeconds) })
        : new(429, "Too many reviews waiting", refusal.Refusal ?? "This address has as many reviews running or waiting as it may.");

    public static ApiProblem TooManyCalls() => new(429, "Too many calls",
        "Slow down a little. This key or this address has made too many calls in the last minute.");

    public static ApiProblem NotReady(string stage) => new(409, "The report is not ready",
        RunStages.IsFinishedStage(stage)
            ? $"The review ended as \"{stage}\" without a report. Its status says why."
            : "The review is still running. Follow its status, and ask again when the stage is \"Complete\".",
        new Dictionary<string, object?> { ["stage"] = stage });

    public static ApiProblem MissingEditKey() => new(401, "The edit key is missing",
        "Send the review's edit key in the X-Edit-Key header. It came back with the review when it started.");

    public static ApiProblem WrongEditKey(string action = "cancel it") => new(403, "The edit key does not fit",
        $"Only the edit key that came back when this review started can {action}.");

    public static ApiProblem BadReframeAnswer(string detail) => new(400, "The answer cannot be used", detail);

    public static ApiProblem NotAwaitingReframe(string stage) => new(409, "The review is not waiting for an answer",
        RunStages.IsFinishedStage(stage)
            ? $"The review has already ended as \"{stage}\"."
            : "The review is not paused for too few studies on this server, or the pause was answered already. Its status shows where it stands.",
        new Dictionary<string, object?> { ["stage"] = stage });

    public static ApiProblem NotCancellable(string stage) => new(409, "The review is not running",
        RunStages.IsFinishedStage(stage)
            ? $"The review has already ended as \"{stage}\", so there is nothing to cancel."
            : "The review is not running on this server, or it is being cancelled already. Its status shows where it stands.",
        new Dictionary<string, object?> { ["stage"] = stage });

    public static ApiProblem NoRun() => new(404, "No review with this id",
        "There is no review with this id. Runs are deleted some days after they finish.");

    public static ApiProblem NotSystematic() => new(404, "Not a systematic review",
        "This run is another kind of review. The API serves systematic reviews only.");

    public static ApiProblem SentenceNotFound() => new(404, "That sentence is not in the report",
        "None of the checked citations has this sentence. Copy the sentence from the report's text, as get_review_report gives it.");

    public static ApiProblem NotJson() => new(415, "The call must be JSON",
        "Send the call as JSON, with the header Content-Type: application/json.");

    public static ApiProblem Plain(int status) => new(status, Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(status) is { Length: > 0 } phrase ? phrase : "The request failed",
        status switch
        {
            404 => "There is nothing at this address. The API's addresses are listed at /openapi/v1.json.",
            405 => "This address does not take this method. The API's addresses and methods are listed at /openapi/v1.json.",
            415 => "Send the body as JSON, with the header Content-Type: application/json.",
            _ => "The request could not be answered. The API's addresses are listed at /openapi/v1.json.",
        });

    public static ApiProblem ForeignOrigin() => new(403, "This origin may not call the MCP address",
        "The request carries an Origin header that is not this site's own. Call the MCP address from a server-side client, which sends no Origin, or ask the operator to list the origin in Mcp:AllowedOrigins.");

    public static ApiProblem BadCall() => new(400, "The call is not a valid MCP message",
        "The body is JSON, but the call's own fields are missing or have the wrong type.");
}
