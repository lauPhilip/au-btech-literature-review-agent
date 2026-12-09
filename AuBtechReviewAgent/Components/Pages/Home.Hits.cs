namespace AuBtechReviewAgent.Components.Pages;

// "Check matches" on the review form (issue #1385): the query and the reviewed search strings are counted in the
// selected databases with the run's own keys, years and arXiv categories (CountSearchHitsAsync), and SearchHitsPanel
// shows the totals. No model is asked. A page may check five times before a reload, and the address is limited per
// hour (ActionLimiter.CountMatches), since each check calls every selected database once per string. The strings
// counted are remembered, so the panel can say when they changed after the check.
public partial class Home
{
    internal AuBtechReviewAgent.SearchHitCheck? hitCheck;
    internal bool countingHits;
    internal string? hitsError;
    internal int hitChecksLeft = 5;
    internal string? hitsSignature;

    internal List<string> StringsToCount()
    {
        var extra = (reviewedSearchStrings ?? new List<string>()).Select(s => AuBtechReviewAgent.ReviewInputGuard.Normalize(s, singleLine: true));
        return AuBtechReviewAgent.PrismaReviewEngine.WithPrimaryQuery(AuBtechReviewAgent.ReviewInputGuard.Normalize(searchQuery, singleLine: true).Trim(), extra);
    }

    internal bool CanCheckHits() =>
        !countingHits && hitChecksLeft > 0 && !string.IsNullOrWhiteSpace(searchQuery) && SelectedAvailableSources().Count > 0;

    internal bool HitsStale() => hitCheck != null && hitsSignature != Signature(StringsToCount());

    internal async Task CheckMatches()
    {
        if (!CanCheckHits()) return;
        if (!Actions.TryTake(AuBtechReviewAgent.ActionLimiter.CountMatches, clientAddress, out string limited))
        {
            hitsError = limited;
            return;
        }
        countingHits = true;
        hitsError = null;
        hitChecksLeft--;
        var strings = StringsToCount();
        try
        {
            var request = new AuBtechReviewAgent.ReviewRequest(strings[0], reviewObjective, inclusionCriteria, exclusionCriteria, maxResults,
                UserKeys: runKeys, SelectedSources: SelectedAvailableSources(), YearFrom: yearFrom, YearTo: yearTo,
                SearchStrings: strings.Skip(1).ToList(), ArxivCategories: ArxivCategoriesSent());
            hitCheck = await ReviewEngine.CountSearchHitsAsync(request);
            hitsSignature = Signature(strings);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogInformation("Match count failed: {Error}", ex.GetType().Name);
            hitsError = "The databases could not be asked just now. Try again in a moment.";
        }
        finally
        {
            countingHits = false;
        }
    }

    private static string Signature(IEnumerable<string> strings) => string.Join("\n", strings).ToLowerInvariant();
}
