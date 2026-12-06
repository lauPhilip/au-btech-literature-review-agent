using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// The site's own citation numbers (issue #620), for /citation-numbers: how the citations of every finished systematic
// review on this server fared, in total and per quarter ("2026 Q4"), computed in code from the lines of the metrics store
// (RunMetricsStore) each time the page is asked for. No file is stored and no model writes any of it. The verdicts are
// those of RunMetrics.CitationsFinal, the text as the reader gets it; citations the repair removed are counted apart.
// The partly supported share is always shown, even at zero, and a percentage never rounds a count above zero to 0%.
// Multivocal runs are never counted: their module is still in preview, and the store keeps the two kinds apart
// (RunMetricsStore.ReadAll); one that reaches this code all the same is left out.
public static class CitationNumbers
{
    public sealed record Period(string Label, int Runs, int Studies, VerdictCounts Citations, int Removed,
        IReadOnlyList<(string Model, int Runs)> Models);

    public sealed record Summary(Period Total, IReadOnlyList<Period> Quarters)
    {
        public bool IsEmpty => Total.Runs == 0;
    }

    public static readonly IReadOnlyList<(string Name, Func<VerdictCounts, int> Count)> Verdicts = new (string, Func<VerdictCounts, int>)[]
    {
        ("Supported", v => v.Supported),
        ("Partly supported", v => v.PartiallySupported),
        ("Not supported", v => v.NotSupported),
        ("Not enough evidence (abstract only)", v => v.InsufficientEvidence),
        ("Could not be confirmed (quote not found)", v => v.Unverifiable),
    };

    public static Summary From(IEnumerable<RunMetrics> runs)
    {
        var systematic = runs.Where(r => !r.IsMultivocal).ToList();
        var quarters = systematic
            .Select(r => (Run: r, Quarter: QuarterOf(r.CompletedUtc)))
            .Where(x => x.Quarter != null)
            .GroupBy(x => x.Quarter!)
            .OrderByDescending(g => g.Key, StringComparer.Ordinal)
            .Select(g => PeriodOf(g.Key, g.Select(x => x.Run).ToList()))
            .ToList();
        return new Summary(PeriodOf("All runs", systematic), quarters);
    }

    public static string? QuarterOf(string completedUtc) =>
        DateTime.TryParse(completedUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t)
            ? $"{t.Year} Q{(t.Month - 1) / 3 + 1}"
            : null;

    public static string Percent(int count, int total)
    {
        if (total <= 0) return "–";
        double share = 100.0 * count / total;
        if (count > 0 && share < 0.5) return "<1%";
        return Math.Round(share, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + "%";
    }

    private static Period PeriodOf(string label, IReadOnlyList<RunMetrics> runs)
    {
        var sum = new VerdictCounts();
        foreach (var r in runs)
        {
            var c = r.CitationsFinal ?? new VerdictCounts();
            sum.Total += c.Total;
            sum.Supported += c.Supported;
            sum.PartiallySupported += c.PartiallySupported;
            sum.NotSupported += c.NotSupported;
            sum.InsufficientEvidence += c.InsufficientEvidence;
            sum.Unverifiable += c.Unverifiable;
        }
        var models = runs.GroupBy(r => string.IsNullOrWhiteSpace(r.Model) ? "Not recorded" : r.Model.Trim())
            .Select(g => (Model: g.Key, Runs: g.Count()))
            .OrderByDescending(m => m.Runs).ThenBy(m => m.Model, StringComparer.Ordinal)
            .ToList();
        return new Period(label, runs.Count, runs.Sum(r => r.Included), sum, runs.Sum(r => r.Removed), models);
    }
}
