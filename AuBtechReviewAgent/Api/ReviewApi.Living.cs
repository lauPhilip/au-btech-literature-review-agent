using System;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// Living reviews through the API (decision 0029, step L6), on the same terms as the form: only while the living card
// opens on this server (ReviewModulesOptions.Shows), so it stays out of sight in production until the card is switched
// on; while it is closed, the input guard refuses the living method as it refuses any closed card. A start with "living" (the plan: cadence, endDate, retireAfterQuietUpdates) makes version 1 and is checked like
// any start, with the plan's own rules. A start with "updatesRun" makes the next version of a finished living run on
// this server, and needs that run's edit key in X-Edit-Key, as the form offers "Update this review" only to the browser
// that started it. The update repeats the earlier version's own request (LivingUpdate.RequestFor) with the caller's
// keys, so every other field of the body is not used. Its checks that need no file (living, finished, not retired) come
// before a start is counted; the new run's folder is seeded once it is admitted, and a parent the seed refuses gives
// the place back.
public sealed partial class ReviewApi
{
    public const string UpdateKeyAction = "update it";
    public const string NotOpen = "Living reviews are not open on this server yet, so updatesRun cannot be used.";

    private bool LivingOpens => _engine.Modules.Shows(LivingProfile.Key);

    private static string? LivingProblem(StartReviewBody body) =>
        body.Living != null && body.UpdatesRun != null
            ? "Send living to start a living review, or updatesRun to update one, not both. An update keeps its plan."
            : null;

    private ApiResult<ReviewRequest>? UpdateRequest(StartReviewBody body, string? editKey, UserApiKeys userKeys)
    {
        if (body.UpdatesRun is not Guid parentRun) return null;
        if (!LivingOpens) return ApiProblems.Invalid("This update cannot start.", new[] { NotOpen });
        if (LivingProblem(body) is { } problem) return ApiProblems.Invalid("This update cannot start.", new[] { problem });
        if (_engine.LoadState(parentRun) is not { } parent || !LivingProfile.IsLiving(parent.Method) || parent.CompletedUtc == null)
            return ApiProblems.Invalid("This update cannot start.", new[] { $"updatesRun {parentRun} is not a finished living review on this server." });
        if (string.IsNullOrWhiteSpace(editKey)) return ApiProblems.MissingEditKey();
        if (!_engine.CanEdit(parentRun, editKey)) return ApiProblems.WrongEditKey(UpdateKeyAction);
        if (LivingNoteText.Retires(parent)) return ApiProblems.Invalid("This update cannot start.", new[] { PrismaReviewEngine.RetiredProblem });
        return ApiResult<ReviewRequest>.Ok(LivingUpdate.RequestFor(parent, userKeys));
    }

    private async Task<string?> SeedAsync(StartReviewBody body, Guid runId)
    {
        if (body.UpdatesRun is not Guid parentRun) return null;
        var parent = await _engine.SeedUpdateAsync(parentRun, runId);
        if (parent.Accepted) return null;
        _engine.Coordinator.Withdraw(runId);
        return string.Join(" ", parent.Problems);
    }

    private static ReviewRequest WithLiving(ReviewRequest request, StartReviewBody body) =>
        body.Living == null ? request : request with { Method = LivingProfile.Key, Living = LivingProfile.Clean(body.Living) };
}
