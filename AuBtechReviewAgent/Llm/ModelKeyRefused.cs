using System;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.SemanticKernel;

namespace AuBtechReviewAgent;

// The two ways a run's model calls end it as Failed (#983). ModelKeyRefusedException: the model server refused the
// run's key (HTTP 401 or 403). Runs 6a2ef2d5, af89469e and cdcc827d were started with a key that had expired; every one
// of their 17 to 22 calls was refused, each step swallowed its own failure, and the page said "The review is complete.
// The report is ready". A refused key does not get better within a run, so the first refusal stops every later call
// (RecordingChatCompletionService) and the run ends Failed with the plain message, which gives the expiry date when the
// server names one (Mistral: "Your API key expired on 2026-12-01."). The refusal is looked for in the exception and its
// inner exceptions. AllModelCallsFailedException: every model call of a run failed, so nothing in its report came from
// the model.
public sealed class ModelKeyRefusedException(HttpStatusCode status, string? expiredOn, Exception? inner = null)
    : Exception($"The model server refused the key ({(int)status}).", inner)
{
    public HttpStatusCode Status { get; } = status;

    public string? ExpiredOn { get; } = expiredOn;

    public string PlainMessage => ExpiredOn != null
        ? $"The model key was refused: it expired on {ExpiredOn}. No further model calls were made. Add a valid key and start the review again."
        : "The model key was refused or has expired. No further model calls were made. Check the key and start the review again.";

    public static ModelKeyRefusedException? From(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
        {
            if (e is ModelKeyRefusedException refused) return refused;
            HttpStatusCode? status = e switch
            {
                HttpOperationException hoe => hoe.StatusCode,
                System.Net.Http.HttpRequestException hre => hre.StatusCode,
                _ => null,
            };
            if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return new ModelKeyRefusedException(status.Value, ExpiryDate(e is HttpOperationException h ? h.ResponseContent + " " + e.Message : e.Message), e);
        }
        return null;
    }

    public static string? ExpiryDate(string? text)
    {
        var match = Regex.Match(text ?? "", @"expired\s+(?:on\s+)?(\d{4}-\d{2}-\d{2})", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        return match.Success ? match.Groups[1].Value : null;
    }
}

public sealed class AllModelCallsFailedException(int calls)
    : Exception($"All {calls} model calls failed.")
{
    public int Calls { get; } = calls;

    public string PlainMessage => $"Every model call of this run failed ({Calls} of {Calls}), so it has no report. Try again later, or check the model key.";
}
