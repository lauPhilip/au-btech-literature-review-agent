using Microsoft.AspNetCore.Components;

namespace AuBtechReviewAgent.Components.Pages;

// Updating a living review from the site (decision 0029, step L6). A finished living run that this browser started,
// and that has not retired, offers "Update this review", which opens /review?method=living&update={run}: the form is
// filled from that run, as "New review with these settings" fills it, and says what the update does. On Start, after
// the run is admitted and counted, the new run's folder is seeded with the earlier run's archive (SeedUpdateAsync on
// the engine); a refused parent gives the run back and says why. The update's request is the earlier version's own
// (LivingUpdate.RequestFor) with this browser's keys, so the search is repeated as it was and changes to the form are
// not used, which the notice says.
public partial class Home
{
    [SupplyParameterFromQuery(Name = "update")] public Guid? Update { get; set; }

    internal Guid? updateOf;
    private Guid? prefilledUpdate;
    private AuBtechReviewAgent.ReviewRequest? updateRequest;

    internal bool CheckUpdateParameter()
    {
        if (Update is not Guid id || id == Guid.Empty || id == prefilledUpdate || isSearching) return false;
        prefilledUpdate = id;
        PrefillFrom(id);
        var earlier = ReviewEngine.LoadState(id);
        if (earlier == null || !AuBtechReviewAgent.LivingProfile.IsLiving(earlier.Method))
        {
            updateOf = null;
            prefillNotice = "That run is not a living review on this server, so it cannot be updated here.";
            return true;
        }
        updateOf = id;
        if (earlier.Living != null) livingPlan = earlier.Living;
        prefillNotice = $"This starts an update of version {AuBtechReviewAgent.LivingPaperText.VersionOf(earlier)} of this living review. " +
            "It repeats the search with the same question, criteria, sources and search strings, screens only records no earlier version screened, " +
            "and makes the next version. Changes to the form are not used.";
        return true;
    }

    internal bool CanUpdate(AuBtechReviewAgent.ReviewState? run) =>
        run != null && canEdit && AuBtechReviewAgent.LivingProfile.IsLiving(run.Method) && run.CompletedUtc != null && !AuBtechReviewAgent.LivingNoteText.Retires(run);

    internal async Task<string?> SeedUpdateAsync(Guid runId)
    {
        updateRequest = null;
        if (updateOf is not Guid parentRun) return null;
        var parent = await ReviewEngine.SeedUpdateAsync(parentRun, runId);
        if (!parent.Accepted) return string.Join(" ", parent.Problems);
        updateRequest = AuBtechReviewAgent.LivingUpdate.RequestFor(parent.Ledger!, runKeys);
        updateOf = null;
        return null;
    }

    internal AuBtechReviewAgent.ReviewRequest ForUpdate(AuBtechReviewAgent.ReviewRequest typed) =>
        updateRequest is { } update ? update with { ReframeWhenTooFew = false } : typed;
}
