using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

/// <summary>
/// The site's own citation numbers (issue #620), for /citation-numbers: how the citations of every finished systematic
/// review on this server fared, in total and per quarter, computed in code from the lines of the metrics store
/// (RunMetricsStore) each time the page is asked for. No file is stored and no model writes any of it. The verdicts
/// are those of <see cref="RunMetrics.CitationsFinal"/>, the text as the reader gets it, and the partly supported
/// share is always shown, even at zero. Multivocal runs are never counted: their module is still in preview, and the
/// store keeps the two kinds apart (RunMetricsStore.ReadAll).
/// </summary>
public static class CitationNumbers
{
    /// <summary>The figures of a stretch of time: all runs, or one quarter.</summary>
    /// <param name="Label">"All runs", or a quarter such as "2026 Q4".</param>
    /// <param name="Runs">Finished runs counted.</param>
    /// <param name="Studies">Studies included, summed over the runs.</param>
    /// <param name="Citations">The final verdicts, summed over the runs.</param>
    /// <param name="Removed">Citations the repair removed as not supported; they are not in <paramref name="Citations"/>.</param>
    /// <param name="Models">Each model and the number of runs made with it, most used first.</param>
    public sealed record Period(string Label, int Runs, int Studies, VerdictCounts Citations, int Removed,
        IReadOnlyList<(string Model, int Runs)> Models);

    /// <summary>The total over every run, and the quarters, newest first.</summary>
    public sealed record Summary(Period Total, IReadOnlyList<Period> Quarters)
    {
        public bool IsEmpty => Total.Runs == 0;
    }

    /// <summary>The verdicts in the order the page shows them, with the count each takes from a <see cref="VerdictCounts"/>.</summary>
    public static readonly IReadOnlyList<(string Name, Func<VerdictCounts, int> Count)> Verdicts = new (string, Func<VerdictCounts, int>)[]
    {
        ("Supported", v => v.Supported),
        ("Partly supported", v => v.PartiallySupported),
        ("Not supported", v => v.NotSupported),
        ("Not enough evidence (abstract only)", v => v.InsufficientEvidence),
        ("Could not be confirmed (quote not found)", v => v.Unverifiable),
    };

    /// <summary>The summary of these runs. A multivocal run that reaches it all the same is left out.</summary>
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

    /// <summary>"2026 Q4" for a completion time in October to December 2026; null when the time cannot be read.</summary>
    public static string? QuarterOf(string completedUtc) =>
        DateTime.TryParse(completedUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t)
            ? $"{t.Year} Q{(t.Month - 1) / 3 + 1}"
            : null;

    /// <summary>A whole-number percentage of the citations, "–" when there are none; it never rounds a count above zero to 0%.</summary>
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
