using System;
using System.Linq;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The plan with match counts (#1385): when the body says countMatches, the plan's search strings are counted in the
// databases a start would search, with the same keys, years and arXiv categories (CountSearchHitsAsync), and the totals
// come back in Matches. No model is asked and nothing is written. Only a body that could start is counted, so no string
// the input check would stop is sent to a database. A count asks every database once per string, so CountsPerMinute per
// key and per address keeps it from hammering the databases; past it, or with errors in the body, the plan still
// answers, and Matches says in its note why nothing was counted. The strings the model would propose during the run do
// not exist yet and are not counted; the note says so.
public sealed partial class ReviewApi
{
    public const int CountsPerMinute = 5;

    private readonly PartitionedRateLimiter<string> _counts = PartitionedRateLimiter.Create<string, string>(partition => RateLimitPartition.GetFixedWindowLimiter(
        partition, _ => new FixedWindowRateLimiterOptions { PermitLimit = CountsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

    public async Task<ApiResult<ApiReviewPlan>> PlanAsync(StartReviewBody? body, ApiCallerKeys? keys, string clientAddress, CancellationToken stop = default)
    {
        var result = Plan(body, keys, clientAddress);
        if (result.Value is not { } plan || body?.CountMatches != true) return result;
        if (!plan.CanStart)
            return ApiResult<ApiReviewPlan>.Ok(plan with { Matches = NotCounted("Not counted: fix the errors and the input check first, so that only strings a start would search are sent.") });
        if (!TryTakeCount(Caller(keys)!, clientAddress, out var wait))
            return ApiResult<ApiReviewPlan>.Ok(plan with { Matches = NotCounted(
                $"Not counted: this key or this address has counted matches {CountsPerMinute} times in the last minute. Try again in {Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds))} seconds.") });

        var userKeys = keys!.ToUserKeys(developer: keys.Model.Length == 0);
        var (_, check, _) = Prepare(body, userKeys);
        var hits = await _engine.CountSearchHitsAsync(check.Request, stop);
        var strings = hits.Strings.Select(s => new ApiPlanStringMatches(s.SearchString, s.NearZero,
            s.Databases.Select(d => new ApiPlanDatabaseMatches(d.Key, d.Source, d.Total, d.Error)).ToList())).ToList();
        string note = $"Each database's own total for each search string, from one search with a page size of 1. No model was asked. A string is near zero when every database that answered reports {SearchHits.NearZero} matches or fewer. A high total does not mean the studies fit."
            + (plan.Search.ModelWouldPropose ? " The model would propose more strings during the run; they do not exist yet, so they are not counted." : "");
        return ApiResult<ApiReviewPlan>.Ok(plan with { Matches = new ApiPlanMatches(strings, hits.Warning, note) });
    }

    private static ApiPlanMatches NotCounted(string note) => new(Array.Empty<ApiPlanStringMatches>(), null, note);

    private bool TryTakeCount(string caller, string clientAddress, out TimeSpan wait)
    {
        wait = TimeSpan.Zero;
        foreach (string partition in new[] { "key:" + _fingerprint.Of(caller), "address:" + _fingerprint.OfAddress(clientAddress) })
        {
            using var lease = _counts.AttemptAcquire(partition);
            if (lease.IsAcquired) continue;
            wait = lease.TryGetMetadata(MetadataName.RetryAfter, out var retry) ? retry : TimeSpan.FromMinutes(1);
            return false;
        }
        return true;
    }
}
