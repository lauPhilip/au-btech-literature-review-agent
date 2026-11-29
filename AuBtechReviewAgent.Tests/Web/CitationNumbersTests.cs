using System.Text.Json;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The site's citation numbers (issue #620), from fixture lines of the metrics store as the store writes them: the
/// totals and the quarters add up, the partly supported share is kept, multivocal runs stay out, and no runs means an
/// empty summary rather than zeros that look like a result.
/// </summary>
public class CitationNumbersTests
{
    /// <summary>One line of runs.jsonl, written and read back as the store does.</summary>
    internal static string Line(string completed, string model, int included, int supported, int partly, int not, int insufficient = 0,
        int unverifiable = 0, int removed = 0, string? type = null) => JsonSerializer.Serialize(new RunMetrics
    {
        RunId = Guid.NewGuid().ToString(),
        CompletedUtc = completed,
        Model = model,
        Included = included,
        Removed = removed,
        ReviewType = type,
        CitationsFinal = new VerdictCounts
        {
            Total = supported + partly + not + insufficient + unverifiable,
            Supported = supported, PartiallySupported = partly, NotSupported = not,
            InsufficientEvidence = insufficient, Unverifiable = unverifiable,
        },
    });

    private static List<RunMetrics> Read(params string[] lines) => lines.Select(l => JsonSerializer.Deserialize<RunMetrics>(l)!).ToList();

    [Fact]
    public void TheTotalAndTheQuartersAddUpFromTheStoredLines()
    {
        var summary = CitationNumbers.From(Read(
            Line("2026-09-30T23:59:00Z", "mistral-medium", 7, supported: 20, partly: 3, not: 1),
            Line("2026-10-02T08:00:00Z", "mistral-medium", 5, supported: 10, partly: 0, not: 0, insufficient: 2, removed: 1),
            Line("2026-11-20T08:00:00Z", "mistral-large", 9, supported: 30, partly: 4, not: 2, unverifiable: 1)));

        Assert.False(summary.IsEmpty);
        Assert.Equal(3, summary.Total.Runs);
        Assert.Equal(21, summary.Total.Studies);
        Assert.Equal(73, summary.Total.Citations.Total);
        Assert.Equal(60, summary.Total.Citations.Supported);
        Assert.Equal(7, summary.Total.Citations.PartiallySupported);
        Assert.Equal(1, summary.Total.Removed);
        Assert.Equal(new[] { ("mistral-medium", 2), ("mistral-large", 1) }, summary.Total.Models);

        Assert.Equal(new[] { "2026 Q4", "2026 Q3" }, summary.Quarters.Select(q => q.Label));
        Assert.Equal(2, summary.Quarters[0].Runs);
        Assert.Equal(49, summary.Quarters[0].Citations.Total);
        Assert.Equal(summary.Total.Runs, summary.Quarters.Sum(q => q.Runs));
        Assert.Equal(summary.Total.Citations.Total, summary.Quarters.Sum(q => q.Citations.Total));
    }

    [Fact]
    public void MultivocalRunsAreNeverCounted()
    {
        var summary = CitationNumbers.From(Read(
            Line("2026-11-01T08:00:00Z", "m", 4, supported: 8, partly: 1, not: 0),
            Line("2026-11-02T08:00:00Z", "m", 40, supported: 80, partly: 10, not: 5, type: "multivocal")));

        Assert.Equal(1, summary.Total.Runs);
        Assert.Equal(4, summary.Total.Studies);
        Assert.Equal(9, summary.Total.Citations.Total);
    }

    [Fact]
    public void NoRunsGiveAnEmptySummary()
    {
        var summary = CitationNumbers.From(Array.Empty<RunMetrics>());
        Assert.True(summary.IsEmpty);
        Assert.Empty(summary.Quarters);
        Assert.Equal("–", CitationNumbers.Percent(0, 0));
    }

    [Fact]
    public void APercentageIsWholeAndASmallShareIsNeverShownAsZero()
    {
        Assert.Equal("82%", CitationNumbers.Percent(60, 73));
        Assert.Equal("0%", CitationNumbers.Percent(0, 73));
        Assert.Equal("<1%", CitationNumbers.Percent(1, 400));
        Assert.Equal("1%", CitationNumbers.Percent(2, 400));
        Assert.Equal("100%", CitationNumbers.Percent(5, 5));
    }

    [Fact]
    public void ATimeThatCannotBeReadIsCountedInTheTotalButInNoQuarter()
    {
        var summary = CitationNumbers.From(Read(Line("not a date", "m", 3, supported: 2, partly: 1, not: 0)));
        Assert.Equal(1, summary.Total.Runs);
        Assert.Empty(summary.Quarters);
        Assert.Equal("2026 Q1", CitationNumbers.QuarterOf("2026-03-31T23:00:00Z"));
        Assert.Equal("2026 Q2", CitationNumbers.QuarterOf("2026-04-01T00:00:00Z"));
    }
}
