// Pins down the figures the Metrics page works out from stored runs (Runs/RunInsights.cs): each value per run, a null
// for a run recorded before the figure was counted, and the pooled values over several runs.
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

public class RunInsightsTests
{
    private static readonly MetricsPrices Prices = new()
    {
        Currency = "USD",
        Models = new() { ["large"] = new ModelPrice { InputPerMillion = 2, CachedInputPerMillion = 1, OutputPerMillion = 6 } },
    };

    private static RunMetrics Full() => new()
    {
        Included = 10, FullTextRetrieved = 7, FullTextShare = 0.7, StudiesCited = 8, StudiesCoded = 9, StudiesUncoded = 1,
        ScreenedTwice = 20, ScreeningAgreed = 19,
        CitationsInitial = new VerdictCounts { Total = 40, Supported = 30 },
        CitationsFinal = new VerdictCounts { Total = 38, Supported = 34 },
        InputTokens = 1_000_000, CachedInputTokens = 250_000, OutputTokens = 500_000,
        CostByStage = new()
        {
            ["screening"] = new StageCost { Seconds = 120 },
            ["citation-check"] = new StageCost { Seconds = 300 },
            ["outline"] = new StageCost { Seconds = 0 },
        },
        CostByModel = new() { ["large"] = new StageCost { InputTokens = 1_000_000, CachedInputTokens = 250_000, OutputTokens = 500_000 } },
    };

    [Fact]
    public void EachFigureIsWorkedOutFromTheStoredRun()
    {
        var r = Full();

        Assert.Equal(0.9, RunInsights.Pabak(r));
        Assert.Equal(0.7, RunInsights.FullTextShare(r));
        Assert.Equal(0.75, RunInsights.FirstSupportedShare(r));
        Assert.Equal(0.8947, RunInsights.FinalSupportedShare(r));
        Assert.Equal(0.8, RunInsights.CitedShare(r));
        Assert.Equal(1, RunInsights.NotInATheme(r));
        Assert.Equal(0.25, RunInsights.CachedInputShare(r));
        Assert.Equal(("citation-check", 300.0), RunInsights.BusiestStage(r));
        // 750,000 × 2 + 250,000 × 1 + 500,000 × 6, per million: 4.75 USD over 10 studies.
        Assert.Equal(0.475, RunInsights.CostPerIncluded(r, Prices));
    }

    [Fact]
    public void ARunRecordedBeforeAFigureWasCountedGivesNullNotZero()
    {
        var old = new RunMetrics();

        Assert.Null(RunInsights.Pabak(old));
        Assert.Null(RunInsights.FullTextShare(old));
        Assert.Null(RunInsights.FirstSupportedShare(old));
        Assert.Null(RunInsights.FinalSupportedShare(old));
        Assert.Null(RunInsights.CitedShare(old));
        Assert.Null(RunInsights.NotInATheme(old));
        Assert.Null(RunInsights.CachedInputShare(old));
        Assert.Null(RunInsights.BusiestStage(old));
        Assert.Null(RunInsights.CostPerIncluded(old, Prices));
        Assert.Null(RunInsights.CostPerIncluded(Full(), MetricsPrices.None));
        Assert.Null(RunInsights.Pabak(new RunMetrics { ScreenedTwice = 0, ScreeningAgreed = 0 }));
        Assert.Null(RunInsights.BusiestStage(new RunMetrics { CostByStage = new() { ["screening"] = new StageCost() } }));
    }

    [Fact]
    public void PooledFiguresAddUpCountsAndLeaveOutRunsWithoutThem()
    {
        var a = Full();
        var b = new RunMetrics
        {
            Included = 30, FullTextRetrieved = 3, StudiesCited = 24, ScreenedTwice = 80, ScreeningAgreed = 60,
            CitationsInitial = new VerdictCounts { Total = 60, Supported = 50 },
            CitationsFinal = new VerdictCounts { Total = 62, Supported = 56 },
            InputTokens = 3_000_000, CachedInputTokens = 0,
        };
        var old = new RunMetrics();
        var runs = new[] { a, b, old };

        Assert.Equal(0.25, RunInsights.PooledFullTextShare(runs));
        Assert.Equal(0.8, RunInsights.PooledFirstSupportedShare(runs));
        Assert.Equal(0.9, RunInsights.PooledFinalSupportedShare(runs));
        Assert.Equal(0.8, RunInsights.PooledCitedShare(runs));
        Assert.Equal(0.58, RunInsights.PooledPabak(runs));
        Assert.Equal(0.0625, RunInsights.PooledCachedInputShare(runs));
        Assert.Equal(0.475, RunInsights.PooledCostPerIncluded(runs, Prices));
        Assert.Equal(2.0, RunInsights.Mean(new double?[] { 1, null, 3 }));

        Assert.Null(RunInsights.PooledPabak(new[] { old }));
        Assert.Null(RunInsights.PooledFullTextShare(new[] { old }));
        Assert.Null(RunInsights.PooledCostPerIncluded(new[] { old }, Prices));
        Assert.Null(RunInsights.Mean(new double?[] { null }));
    }
}
