using System;
using System.Net;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel;

namespace AuBtechReviewAgent;

// When a failed model call is tried again, and after how long. Only temporary errors are retried (408, 5xx, network). A
// rate limit (429) gets more attempts in all than other temporary errors. On 429 and 503 the server's Retry-After is
// followed when it sent one (the model client puts it in Exception.Data under RetryAfterKey; a header is either seconds or
// an HTTP date, and a date in the past means no wait); otherwise the wait doubles with each attempt (2, 4, 8 s ... plus up
// to 0.5 s jitter). No single wait is longer than MaxWait, also when the server asks for longer. The status code and the
// Retry-After are looked for through inner exceptions. The delay and the clock are seams, so tests never sleep.
public sealed class LlmRetryPolicy
{
    public const string RetryAfterKey = "RetryAfter";

    public int MaxAttempts { get; init; } = 4;

    public int MaxAttemptsRateLimited { get; init; } = 6;

    public TimeSpan MaxWait { get; init; } = TimeSpan.FromSeconds(60);

    public Func<int, TimeSpan> Backoff { get; init; } = DefaultBackoff;

    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;

    public static TimeSpan DefaultBackoff(int attempt) =>
        TimeSpan.FromSeconds(Math.Pow(2, attempt)) + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 500));

    public TimeSpan? NextWait(Exception ex, int attempt)
    {
        if (!RecordingChatCompletionService.IsTransient(ex)) return null;
        HttpStatusCode? status = StatusOf(ex);
        int limit = status == HttpStatusCode.TooManyRequests ? Math.Max(MaxAttempts, MaxAttemptsRateLimited) : MaxAttempts;
        if (attempt >= limit) return null;
        TimeSpan wait = status is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable && RetryAfterOf(ex) is { } asked
            ? asked
            : Backoff(attempt);
        if (wait < TimeSpan.Zero) wait = TimeSpan.Zero;
        return wait > MaxWait ? MaxWait : wait;
    }

    public static HttpStatusCode? StatusOf(Exception? ex)
    {
        for (; ex != null; ex = ex.InnerException)
        {
            HttpStatusCode? status = ex switch
            {
                HttpOperationException hoe => hoe.StatusCode,
                System.Net.Http.HttpRequestException hre => hre.StatusCode,
                _ => null
            };
            if (status != null) return status;
        }
        return null;
    }

    public static TimeSpan? RetryAfterOf(Exception? ex)
    {
        for (; ex != null; ex = ex.InnerException)
            if (ex.Data.Contains(RetryAfterKey) && ex.Data[RetryAfterKey] is TimeSpan wait) return wait;
        return null;
    }

    public static TimeSpan? Parse(RetryConditionHeaderValue? header, DateTimeOffset now)
    {
        if (header?.Delta is { } delta) return delta < TimeSpan.Zero ? TimeSpan.Zero : delta;
        if (header?.Date is { } date) return date > now ? date - now : TimeSpan.Zero;
        return null;
    }
}
