using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// What the REST API and the MCP server do, in one place: start a systematic review with the caller's own keys, and read
// where it stands. Both doors call these methods, so they share the input guard, the run slots, the queue and the
// limits with each other and with the New review form. A start and a dry run (Plan) both call Prepare, so they refuse
// the same requests for the same reasons. No databases asked for means every one the caller's keys reach.
//
// The caller's model key goes into the run's ReviewRequest and nowhere else. It may be for any provider the server offers
// (X-Model-Provider, #1366); a provider it may not use is refused before anything else (ModelChoice), and the key is
// checked with that provider. The engine resolves it into the chat
// service and never writes the request's keys (the protocol is written with UserKeys = null). There are no free reviews
// here: without the caller's own key nothing starts, and the server's key is never a fallback. The one exception is the
// developer token (X-Dev-Token, issue #1135): a request with no Mistral key and the server's own Quota:AdminToken runs
// on the server's keys, so a maintainer's script sends no key at all; only such a run may use the server's Elsevier and IEEE
// keys (decision 2026-12-09), and a caller with their own Mistral key searches Scopus and IEEE Xplore with their own keys. The token is compared in constant time
// (RunQuotaService.IsValidAdminToken); a wrong one, or one sent to a server with none, gets the same answer as no key, so
// the answer does not tell whether a token is set. Its starts are limited like any key's, under the token's fingerprint. A key Mistral refuses
// never takes a place in the line (issue #856); Mistral not answering is not a refusal. A full line, or a client with
// its share, is refused before a start is counted. Starting is what costs, so starts are limited per key and per
// address to as many an hour as the form allows with an own key (Quota:OwnKeyRunsPerHour; 0 means no limit), shared
// across instances when ConnectionStrings:Runs is set (issue #851). The run does not carry the request's context for
// the minutes it takes. Why a run failed is in its ledger, logged by the engine; only the exception's type is logged here.
// A start may name an earlier run in reframesRun only when that run stopped to search again (#1384), so the link is true.
// A start may also begin a living review, or update one with its edit key (ReviewApi.Living, decision 0029).
public sealed partial class ReviewApi
{
    public const int DefaultMaxResults = 5;

    private readonly PrismaReviewEngine _engine;
    private readonly RunQuotaService _quota;
    private readonly ApiKeyFingerprint _fingerprint;
    private readonly StartLimits _starts;
    private readonly IModelKeyCheck _keyCheck;

    private static ILogger Log => AppLog.For<ReviewApi>();

    public ReviewApi(PrismaReviewEngine engine, RunQuotaService quota, ApiKeyFingerprint fingerprint, IModelKeyCheck keyCheck, ILimitStore? limits = null)
    {
        _engine = engine;
        _quota = quota;
        _fingerprint = fingerprint;
        _keyCheck = keyCheck;
        _starts = new StartLimits(limits ?? new MemoryLimitStore(), fingerprint, quota.Options.OwnKeyRunsPerHour);
    }

    public async Task<ApiResult<ReviewStarted>> StartAsync(StartReviewBody? body, ApiCallerKeys? keys, string clientAddress, string baseUrl, string? parentEditKey = null)
    {
        if (Caller(keys) is not { } caller) return ApiProblems.MissingKey();
        if (_engine.Llm.IsOpenAICompatible) return ApiProblems.NoMistral();
        if (body == null) return ApiProblems.Invalid("The request has no body. Send the review's fields as JSON.", Array.Empty<string>());

        bool developer = keys!.Model.Length == 0;
        var userKeys = keys.ToUserKeys(developer);
        var model = _engine.ChooseModel(userKeys);
        if (model.Refused) return ApiProblems.ProviderRefused(model.Refusal!);
        var update = UpdateRequest(body, parentEditKey, userKeys);
        if (update?.Problem != null) return update.Problem;
        var (request, check, problems) = update == null ? Prepare(body, userKeys) : (update.Value!, ReviewInputGuard.Check(update.Value!, _engine.Modules), new List<string>());
        if (problems.Count > 0) return ApiProblems.Invalid("Some fields need a change before the review can start.", problems);
        if (update == null && check.Flags.Count > 0 && !body.AcceptFlaggedInput) return ApiProblems.Flagged(check.Flags.Select(f => f.ToString()).ToList());

        if (!developer && await _keyCheck.IsRefusedAsync(model.Provider, LlmFactory.Endpoint(model.Options), model.Key)) return ApiProblems.KeyRefused(model.Provider);

        var runId = Guid.NewGuid();
        var admission = _engine.Coordinator.TryAdmit(runId, clientAddress);
        if (!admission.Admitted) return ApiProblems.Busy(admission);
        if (!_starts.TryTake(caller, clientAddress, out var wait))
        {
            _engine.Coordinator.Withdraw(runId);
            return ApiProblems.TooMany(wait);
        }
        if (await SeedAsync(body, runId) is { } seedProblem) return ApiProblems.Invalid("This update cannot start.", new[] { seedProblem });

        string editKey = _engine.ClaimRun(runId);
        var engine = _engine;
        using (ExecutionContext.SuppressFlow())
        {
            _ = Task.Run(async () =>
            {
                try { await engine.RunReviewAsync(runId, request); }
                catch (Exception ex)
                {
                    Log.LogDebug("API run {RunId} ended with {Error}", runId, ex.GetType().Name);
                }
            });
        }
        Log.LogInformation(developer ? "API run {RunId} started with developer access" : "API run {RunId} started", runId);
        return ApiResult<ReviewStarted>.Ok(new ReviewStarted(runId, editKey, RunStages.StageQueued, LinksFor(runId, baseUrl)));
    }

    private string? Caller(ApiCallerKeys? keys) =>
        keys == null ? null
        : keys.Model.Length > 0 ? keys.Model
        : _quota.IsValidAdminToken(keys.DevToken) ? keys.DevToken
        : null;

    private (ReviewRequest Request, InputCheck Check, List<string> Problems) Prepare(StartReviewBody body, UserApiKeys userKeys)
    {
        var problems = new List<string>();
        string kind = string.IsNullOrWhiteSpace(body.VisualSummary) ? ArtifactKinds.ConceptMap : body.VisualSummary.Trim();
        if (!ArtifactKinds.All.Any(k => k.Key == kind))
            problems.Add($"Visual summary \"{Clip(kind)}\" is not one of: {string.Join(", ", ArtifactKinds.All.Select(k => k.Key))}.");
        var sources = PickSources(body.Databases, userKeys, problems);
        int maxYear = DateTime.UtcNow.Year + 1;
        foreach (var (name, year) in new[] { ("Year from", body.YearFrom), ("Year to", body.YearTo) })
        {
            if (year != 0 && (year < 1800 || year > maxYear)) problems.Add($"{name} is {year}; use 0 for no limit, or a year from 1800 to {maxYear}.");
        }

        var request = new ReviewRequest(body.SearchWords ?? "", body.Objective ?? "", body.Inclusion ?? "", body.Exclusion ?? "",
            _quota.MaxResultsFor(QuotaTier.OwnKey, body.MaxResultsPerSource ?? DefaultMaxResults),
            body.PeerReviewOnly, body.VisualSummaryNote ?? "", userKeys, sources, body.YearFrom, body.YearTo,
            HumanScreeningReview: false, DualScreening: body.DualScreening ?? true, CitationChaining: body.CitationChaining,
            ArtifactKind: kind, SearchStrings: body.SearchStrings, Method: ReviewMethod.SystematicKey,
            ResearchQuestions: body.ResearchQuestions, ArxivCategories: body.ArxivCategories, ExtractionFields: body.ExtractionFields,
            Frame: body.Frame == null ? null : new QuestionFrame(body.Frame.Kind ?? "", body.Frame.Elements ?? new Dictionary<string, string>()),
            ReframeWhenTooFew: body.ReframeWhenTooFew, ReframesRun: body.ReframesRun);
        request = WithLiving(request, body);
        if (LivingProblem(body) is { } living) problems.Add(living);
        if (body.ReframesRun is { } earlier && ReframesProblem(earlier) is { } reframes) problems.Add(reframes);
        var check = ReviewInputGuard.Check(request, _engine.Modules);
        problems.AddRange(check.Errors);
        return (request, check, problems);
    }

    private string? ReframesProblem(Guid earlier)
    {
        if (_engine.LoadHeader(earlier)?.Module != ReviewMethod.SystematicKey) return $"reframesRun {earlier} is not a systematic review on this server.";
        return _engine.LoadState(earlier)?.Reframe?.Choice == ReframeFile.Reframed ? null
            : $"reframesRun {earlier} did not stop to search again, so this review cannot name it. Answer its pause with a query first.";
    }

    private List<string> PickSources(List<string>? asked, UserApiKeys keys, List<string> problems)
    {
        if (asked == null || asked.Count == 0)
            return _engine.GetSourceAvailability(keys).Where(s => s.Value).Select(s => s.Key).ToList();
        var picked = new List<string>();
        foreach (string name in asked.Take(SourceCatalog.All.Count + 1))
        {
            if (SourceCatalog.Find(name ?? "") is { } source) { if (!picked.Contains(source.Key)) picked.Add(source.Key); }
            else problems.Add($"Database \"{Clip(name ?? "")}\" is not one of: {string.Join(", ", SourceCatalog.AllKeys)}.");
        }
        return picked;
    }

    internal static ReviewLinks LinksFor(Guid runId, string baseUrl) => new(
        $"{baseUrl}/api/v1/reviews/{runId}",
        $"{baseUrl}/review/{runId}");

    internal static string Clip(string value) => value.Length <= 40 ? value : value[..40] + "…";
}
