using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.RateLimiting;

namespace AuBtechReviewAgent;

// The dry run (#842): the checks and the protocol of a start, without a run, a file or a model call. It shares Prepare
// and the engine's ProtocolFor with a start, so what it shows is what a start would write. The key (or the developer
// token, issue #1135) must be there, as for a start, but it is not used: no run slot is taken, no start is counted and
// nothing is written. Errors in the body are part of the answer, not a failure. Without errors the protocol is written as a start would write it; a flagged body
// shows it with the flags it would record. A provider the caller may not use is the first error, and the keys name the
// provider the run would use (#1366). A plan costs nothing, so PlansPerMinute per key and per address only keeps the
// answer from being a way to hammer the server.
public sealed partial class ReviewApi
{
    public const int PlansPerMinute = 30;

    private readonly PartitionedRateLimiter<string> _plans = PartitionedRateLimiter.Create<string, string>(partition => RateLimitPartition.GetFixedWindowLimiter(
        partition, _ => new FixedWindowRateLimiterOptions { PermitLimit = PlansPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

    public ApiResult<ApiReviewPlan> Plan(StartReviewBody? body, ApiCallerKeys? keys, string clientAddress)
    {
        if (Caller(keys) is not { } caller) return ApiProblems.MissingKey();
        if (_engine.Llm.IsOpenAICompatible) return ApiProblems.NoMistral();
        if (!TryTakePlan(caller, clientAddress, out var wait)) return TooManyPlans(wait);
        if (body == null) return ApiProblems.Invalid("The request has no body. Send the review's fields as JSON.", Array.Empty<string>());

        var userKeys = keys!.ToUserKeys(developer: keys.Model.Length == 0);
        var model = _engine.ChooseModel(userKeys);
        var (request, check, problems) = Prepare(body, userKeys);
        if (model.Refused) problems.Insert(0, model.Refusal!);
        var cleaned = check.Request;
        var asked = PrismaReviewEngine.SelectedSourceKeys(request);
        var availability = _engine.GetSourceAvailability(userKeys);
        var searched = asked.Where(k => availability.TryGetValue(k, out bool usable) && usable).ToList();
        var databases = asked.Select(k =>
        {
            var option = SourceCatalog.Find(k)!;
            return new ApiPlanDatabase(option.Key, option.DisplayName, searched.Contains(option.Key), $"{option.DisplayName}: {_engine.KeyUsedFor(option, userKeys)}");
        }).ToList();

        bool given = cleaned.SearchStrings != null;
        var strings = given ? PrismaReviewEngine.WithPrimaryQuery(cleaned.Query, cleaned.SearchStrings!) : new List<string> { cleaned.Query };
        var search = new ApiPlanSearch(cleaned.Query, strings, !given, request.MaxResultsPerSource,
            searched.Select(k => new ApiPlanSource(k, strings)).ToList());

        var flags = check.Flags.Select(f => new ApiPlanFlag(f.Field, ReviewInputGuard.Describe(f.Pattern), f.Excerpt)).ToList();
        var inputCheck = new ApiPlanInputCheck(flags.Count > 0 && !body.AcceptFlaggedInput, body.AcceptFlaggedInput, flags);
        bool canStart = problems.Count == 0 && !inputCheck.NeedsAcceptFlaggedInput;

        string? protocol = problems.Count > 0 ? null
            : _engine.ProtocolFor(Guid.Empty, cleaned, searched, DateTime.UtcNow, check.Flags.Select(f => f.ToString()).ToList());
        string provider = model.Refused && keys.Provider.Length > 0 ? Clip(keys.Provider) : model.Provider.Name;
        var keyLines = new List<string> { $"{provider}: {(model.Refused ? "cannot be used" : keys.Model.Length > 0 ? "your key" : "the server's key (developer access)")}" };
        keyLines.AddRange(databases.Select(d => d.KeyUsed));
        string note = (given ? "" : "No extra search strings were given, so the model would propose up to three during the run; the plan never asks it. ")
            + "In the protocol, the run id and the time on its third line stand in for the real ones; a start writes its own. "
            + "The extra search strings the run settles on are added to the protocol afterwards, as a dated amendment.";
        return ApiResult<ApiReviewPlan>.Ok(new ApiReviewPlan(canStart, problems, inputCheck, search, databases, keyLines, protocol, note));
    }

    private bool TryTakePlan(string mistralKey, string clientAddress, out TimeSpan wait)
    {
        wait = TimeSpan.Zero;
        foreach (string partition in new[] { "key:" + _fingerprint.Of(mistralKey), "address:" + _fingerprint.OfAddress(clientAddress) })
        {
            using var lease = _plans.AttemptAcquire(partition);
            if (lease.IsAcquired) continue;
            wait = lease.TryGetMetadata(MetadataName.RetryAfter, out var retry) ? retry : TimeSpan.FromMinutes(1);
            return false;
        }
        return true;
    }

    private static ApiProblem TooManyPlans(TimeSpan wait) => new(429, "Too many plans",
        $"This key or this address has asked for {PlansPerMinute} plans in the last minute. Try again in {Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds))} seconds.",
        new Dictionary<string, object?> { ["retryAfterSeconds"] = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)) });
}
