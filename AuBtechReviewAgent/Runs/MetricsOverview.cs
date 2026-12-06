using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// The figures of the Metrics page (Components/Pages/Metrics.razor) for one kind of review, computed in code from the
// stored run metrics: the four headline figures, one row per run (oldest first, as the chart draws them), the totals
// and the groups by app version and settings (the group with the latest run first). Every share is pooled over
// citations or studies, never an average of the runs' own shares, so a short run does not count as much as a long one.
// The citations the second repair pass removed are counted apart from the verdicts.
//
// A run's bar stacks its five verdicts from the bottom up: supported, partly, not supported, abstract only (or not
// judged from the kept text), could not be verified. Each segment has its start and height as a share of the bar;
// verdicts with no citations are left out. A run is named by the first eight characters of its id, and a missing kappa
// shows as "–".
public sealed class MetricsOverview
{
    public IReadOnlyList<RunMetrics> Runs { get; }

    public VerdictCounts Pooled { get; }

    public int Removed { get; }

    public int Included { get; }
    public int StudiesCited { get; }

    public double CoverageShare => Included == 0 ? 0 : (double)StudiesCited / Included;

    public IReadOnlyList<VersionGroup> Groups { get; }

    private MetricsOverview(IReadOnlyList<RunMetrics> runs)
    {
        Runs = runs;
        Pooled = Pool(runs.Select(r => r.CitationsFinal));
        Removed = runs.Sum(r => r.Removed);
        Included = runs.Sum(r => r.Included);
        StudiesCited = runs.Sum(r => r.StudiesCited);
        Groups = runs.GroupBy(r => (r.ShortVersion, r.ConfigFingerprint))
            .Select(g => new VersionGroup(
                g.Key.ShortVersion, g.Key.ConfigFingerprint,
                string.Join(", ", g.First().Settings.Select(kv => $"{kv.Key}={kv.Value}")) + $", model={g.First().Model}",
                g.Count(), Pool(g.Select(r => r.CitationsFinal)),
                Mean(g.Select(r => r.ScreeningKappa)), g.Average(r => r.DurationMinutes),
                g.Max(r => r.CompletedUtc) ?? "") { Removed = g.Sum(r => r.Removed), Members = g.ToList() })
            .OrderByDescending(g => g.LatestUtc, StringComparer.Ordinal)
            .ToList();
    }

    public static MetricsOverview From(IEnumerable<RunMetrics> runs) =>
        new(runs.OrderBy(r => r.CompletedUtc, StringComparer.Ordinal).ToList());

    public double? ScreeningKappa => Mean(Runs.Select(r => r.ScreeningKappa));

    public double MinutesPerRun => Runs.Count == 0 ? 0 : Runs.Average(r => r.DurationMinutes);

    public static int Words(RunMetrics r) => r.SynthesisWords + r.DiscussionWords;

    public static string ShortId(string runId) => runId.Length <= 8 ? runId : runId[..8];

    public static string Completed(string completedUtc) =>
        DateTime.TryParse(completedUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t)
            ? t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : completedUtc;

    public static VerdictCounts Pool(IEnumerable<VerdictCounts> counts)
    {
        var list = counts.ToList();
        return new VerdictCounts
        {
            Total = list.Sum(c => c.Total), Supported = list.Sum(c => c.Supported), PartiallySupported = list.Sum(c => c.PartiallySupported),
            NotSupported = list.Sum(c => c.NotSupported), InsufficientEvidence = list.Sum(c => c.InsufficientEvidence), Unverifiable = list.Sum(c => c.Unverifiable),
        };
    }

    public static IReadOnlyList<BarSegment> Segments(VerdictCounts c)
    {
        var list = new List<BarSegment>();
        if (c.Total <= 0) return list;
        double start = 0;
        foreach (var (verdict, count) in new[]
                 {
                     (Verdict.Supported, c.Supported), (Verdict.Partly, c.PartiallySupported), (Verdict.NotSupported, c.NotSupported),
                     (Verdict.AbstractOnly, c.InsufficientEvidence), (Verdict.Unverifiable, c.Unverifiable),
                 })
        {
            if (count <= 0) continue;
            double share = (double)count / c.Total;
            list.Add(new BarSegment(verdict, start, share));
            start += share;
        }
        return list;
    }

    public static string Percent(double share) => (share * 100).ToString("0", CultureInfo.InvariantCulture) + "%";

    public static string Kappa(double? k) => k is double v ? v.ToString("0.00", CultureInfo.InvariantCulture) : "–";

    private static double? Mean(IEnumerable<double?> values)
    {
        var list = values.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        return list.Count == 0 ? null : list.Average();
    }

    public enum Verdict { Supported, Partly, NotSupported, AbstractOnly, Unverifiable }

    public readonly record struct BarSegment(Verdict Verdict, double Start, double Share);

    public sealed record VersionGroup(string Version, string Fingerprint, string SettingsText, int Runs, VerdictCounts Final,
        double? ScreeningKappa, double MinutesPerRun, string LatestUtc)
    {
        public int Removed { get; init; }

        public IReadOnlyList<RunMetrics> Members { get; init; } = Array.Empty<RunMetrics>();
    }
}
