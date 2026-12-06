// The figures the Metrics page and the downloads work out from a stored run when they are shown: screening agreement
// beyond kappa, how much of the evidence was full text, how the citations fared before and after the repair, the
// studies left out of every theme, the cached share of the input, the stage with the most call time and the cost per
// included study. Rules: every value comes from run-metrics.json (and the price table for the cost), so no model call,
// search or file write is added; a run recorded before a figure was counted gives null, which the page shows as a dash,
// never 0. Pooled figures add up counts over the runs that have them, so a short run weighs less than a long one.
// Sources: PABAK from Byrt, Bishop and Carlin (1993), as in Screening/ScreeningEvaluation.cs (Agreement.Pabak).
using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

public static class RunInsights
{
    public static double? Pabak(RunMetrics r) =>
        r.ScreenedTwice is int n && n > 0 && r.ScreeningAgreed is int agreed ? Math.Round(Agreement.Pabak(agreed, n), 4) : null;

    public static double? FullTextShare(RunMetrics r) => r.Included > 0 ? r.FullTextShare : null;

    public static double? FirstSupportedShare(RunMetrics r) => r.CitationsInitial.Total > 0 ? r.CitationsInitial.SupportedShare : null;

    public static double? FinalSupportedShare(RunMetrics r) => r.CitationsFinal.Total > 0 ? r.CitationsFinal.SupportedShare : null;

    public static double? CitedShare(RunMetrics r) => r.Included > 0 ? Math.Round((double)r.StudiesCited / r.Included, 4) : null;

    public static int? NotInATheme(RunMetrics r) => r.StudiesCoded + r.StudiesUncoded > 0 ? r.StudiesUncoded : null;

    public static double? CachedInputShare(RunMetrics r) =>
        r.InputTokens is long input && input > 0 ? Math.Round((double)Math.Min(r.CachedInputTokens ?? 0, input) / input, 4) : null;

    public static (string Stage, double Seconds)? BusiestStage(RunMetrics r)
    {
        var top = r.CostByStage.Where(kv => kv.Value.Seconds > 0)
            .OrderByDescending(kv => kv.Value.Seconds).ThenBy(kv => kv.Key, StringComparer.Ordinal).FirstOrDefault();
        return top.Key == null ? null : (top.Key, top.Value.Seconds);
    }

    public static double? CostPerIncluded(RunMetrics r, MetricsPrices prices) =>
        r.Included > 0 && prices.Cost(r) is double cost ? Math.Round(cost / r.Included, 4) : null;

    public static double? PooledFullTextShare(IEnumerable<RunMetrics> runs) =>
        Share(runs.Where(r => r.Included > 0).Select(r => ((long)r.FullTextRetrieved, (long)r.Included)));

    public static double? PooledFirstSupportedShare(IEnumerable<RunMetrics> runs) =>
        Share(runs.Select(r => ((long)r.CitationsInitial.Supported, (long)r.CitationsInitial.Total)));

    public static double? PooledFinalSupportedShare(IEnumerable<RunMetrics> runs) =>
        Share(runs.Select(r => ((long)r.CitationsFinal.Supported, (long)r.CitationsFinal.Total)));

    public static double? PooledCitedShare(IEnumerable<RunMetrics> runs) =>
        Share(runs.Select(r => ((long)r.StudiesCited, (long)r.Included)));

    public static double? PooledPabak(IEnumerable<RunMetrics> runs)
    {
        var known = runs.Where(r => r.ScreenedTwice is > 0 && r.ScreeningAgreed != null).ToList();
        int total = known.Sum(r => r.ScreenedTwice!.Value);
        return total == 0 ? null : Math.Round(Agreement.Pabak(known.Sum(r => r.ScreeningAgreed!.Value), total), 4);
    }

    public static double? PooledCachedInputShare(IEnumerable<RunMetrics> runs) =>
        Share(runs.Where(r => r.InputTokens is > 0).Select(r => (Math.Min(r.CachedInputTokens ?? 0, r.InputTokens!.Value), r.InputTokens!.Value)));

    public static double? PooledCostPerIncluded(IEnumerable<RunMetrics> runs, MetricsPrices prices)
    {
        var priced = runs.Where(r => r.Included > 0).Select(r => (Cost: prices.Cost(r), r.Included)).Where(x => x.Cost != null).ToList();
        int included = priced.Sum(x => x.Included);
        return included == 0 ? null : Math.Round(priced.Sum(x => x.Cost!.Value) / included, 4);
    }

    public static double? Mean(IEnumerable<double?> values)
    {
        var known = values.OfType<double>().ToList();
        return known.Count == 0 ? null : known.Average();
    }

    private static double? Share(IEnumerable<(long Part, long Whole)> counts)
    {
        var list = counts.ToList();
        long whole = list.Sum(c => c.Whole);
        return whole <= 0 ? null : Math.Round((double)list.Sum(c => c.Part) / whole, 4);
    }
}
