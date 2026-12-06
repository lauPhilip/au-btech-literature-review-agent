using AuBtechReviewAgent.Components.Pages;
using AuBtechReviewAgent.Components.Paper;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The Metrics page after redesign step 9: the chart with one bar per run (Components/Paper/RunVerdictChart.razor,
/// rendered with Blazor's HtmlRenderer), the page itself (Components/Pages/Metrics.razor, read as source) and the
/// sample runs behind /design/metrics (Components/Pages/Design/SampleMetrics.cs).
/// </summary>
public class MetricsPageTests
{
    private static string? Source(params string[] path)
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Join(root, "AuBtechReviewAgent.sln"))) root = Path.GetDirectoryName(root);
        return root == null ? null : File.ReadAllText(Path.Join(new[] { root, "AuBtechReviewAgent", "Components" }.Concat(path).ToArray()));
    }

    private static int Count(string text, string part) => (text.Length - text.Replace(part, "").Length) / part.Length;

    [Fact]
    public async Task TheChartDrawsEveryRunWithItsShortIdAndATooltip()
    {
        var runs = MetricsOverview.From(SampleMetrics.Runs().Where(r => !r.IsMultivocal)).Runs;

        string html = await RenderChartAsync(runs, grey: false);

        Assert.Equal(runs.Count, Count(html, "<g>"));
        foreach (var run in runs)
        {
            Assert.Contains($">{MetricsOverview.ShortId(run.RunId)}</text>", html);
            Assert.Contains($"<title>Run {MetricsOverview.ShortId(run.RunId)} ", html);
        }
        Assert.Contains(">Run ID</text>", html);
        foreach (string tick in new[] { ">0%<", ">25%<", ">50%<", ">75%<", ">100%<" })
            Assert.Contains(tick, html);
        // Oldest on the left: the first label belongs to the oldest run.
        Assert.True(html.IndexOf(MetricsOverview.ShortId(runs[0].RunId), StringComparison.Ordinal) < html.IndexOf(MetricsOverview.ShortId(runs[^1].RunId), StringComparison.Ordinal));
        Assert.Contains("rotate(-90 ", html);
        Assert.Contains("font-mono", html);
        Assert.Contains("Swipe the chart to see all runs.", html);
        Assert.Contains("role=\"img\" aria-label=\"Stacked bars of the share of each citation verdict in 14 runs", html);
        Assert.Contains("tabindex=\"0\" role=\"region\"", html);
    }

    [Fact]
    public async Task TheChartIsNeverNarrowerThan560Pixels()
    {
        var one = MetricsOverview.From(SampleMetrics.Runs().Take(1)).Runs;

        string html = await RenderChartAsync(one, grey: false);

        Assert.Contains("<svg width=\"560\"", html);
    }

    [Fact]
    public async Task TheGreyLiteratureChartUsesItsOwnWordForTheFifthVerdict()
    {
        var runs = MetricsOverview.From(SampleMetrics.Runs().Where(r => r.IsMultivocal)).Runs;

        string html = await RenderChartAsync(runs, grey: true);

        Assert.Contains("Not judged from the kept text", html);
        Assert.Contains("not judged from the kept text", html);
        Assert.DoesNotContain("Abstract only", html);
    }

    [Fact]
    public void ThePageHasTheFiguresTheJumpLinksAndTheThreeTablesWithTotals()
    {
        // The page is its markup and its code-behind together.
        string? page = Source("Pages", "Metrics.razor") + Source("Pages", "Metrics.razor.cs");
        if (string.IsNullOrEmpty(page)) return; // not run from the repository (packaged tests)

        Assert.Contains("How well the citations hold up", page);
        foreach (string id in new[] { "chart", "shares", "run-data", "by-version" })
        {
            Assert.Contains($"(\"{id}\", ", page);
            Assert.Contains($"<section id=\"{id}\"", page);
        }
        Assert.Contains("data-jump-to=\"@sectionId\"", page);
        Assert.Contains("<RunVerdictChart ", page);
        Assert.Equal(3, Count(page, "<tfoot>"));
        // Each table counts the citations the repair removed on its own (issue #234), with the navy of the verdict bar.
        Assert.Equal(1, Count(page, "@ThSwatch(\"Removed\", \"bg-heading\")"));
        Assert.Equal(2, Count(page, "@Th(\"Removed\", true)"));
        Assert.Equal(3, Count(page, "<td class=\"@TdNum\">@overview.Removed"));
        Assert.Contains("sticky top-0", page);
        // The ?kind= tabs stay, and the old per-run detail is gone (Lau chose to leave it out for now).
        Assert.Contains("/metrics?kind=", page);
        Assert.DoesNotContain("Where the citations", page);
        Assert.DoesNotContain("Cost by stage", page);
    }

    [Fact]
    public void ThePageKeepsItsMarkupAndItsStateInACodeBehind()
    {
        string? page = Source("Pages", "Metrics.razor");
        string? code = Source("Pages", "Metrics.razor.cs");
        if (page == null || code == null) return;

        Assert.True(page.Split('\n').Length <= 300 && code.Split('\n').Length <= 300);
        Assert.Contains("public partial class Metrics", code);
        Assert.Contains("[SupplyParameterFromQuery(Name = \"kind\")]", code);
        Assert.Contains("[Parameter] public bool Sample", code);
        Assert.Contains("protected override async Task OnAfterRenderAsync(bool firstRender)", code);
        Assert.Contains("Quota.ResolveTier(false, token) == AuBtechReviewAgent.QuotaTier.Developer", code);
        Assert.Contains("SampleMetrics.Runs().Where(r => r.IsMultivocal == Grey)", code);
        Assert.Contains("Store.ReadAll(multivocal: Grey)", code);
        Assert.DoesNotContain("OnAfterRenderAsync", page);
        foreach (string inject in new[] { "RunMetricsStore Store", "RunQuotaService Quota", "ProtectedSessionStorage SessionStorage", "ReviewModulesOptions ModuleOptions" })
            Assert.Contains(inject, page);
    }

    [Fact]
    public void TheSampleRunsCoverBothKindsEveryVerdictAndHaveDistinctShortIds()
    {
        var runs = SampleMetrics.Runs();

        Assert.Equal(14, runs.Count(r => !r.IsMultivocal));
        Assert.Equal(4, runs.Count(r => r.IsMultivocal));
        Assert.Equal(runs.Count, runs.Select(r => MetricsOverview.ShortId(r.RunId)).Distinct().Count());
        var pooled = MetricsOverview.Pool(runs.Select(r => r.CitationsFinal));
        Assert.True(pooled.Supported > 0 && pooled.PartiallySupported > 0 && pooled.NotSupported > 0 && pooled.InsufficientEvidence > 0 && pooled.Unverifiable > 0);
        Assert.All(runs, r => Assert.Equal(r.CitationsFinal.Total,
            r.CitationsFinal.Supported + r.CitationsFinal.PartiallySupported + r.CitationsFinal.NotSupported + r.CitationsFinal.InsufficientEvidence + r.CitationsFinal.Unverifiable));
        Assert.True(MetricsOverview.From(runs.Where(r => !r.IsMultivocal)).Groups.Count > 1);
    }

    [Fact]
    public async Task TheVerdictBarShowsRemovedCitationsAsTheirOwnSegment()
    {
        string html = await RenderAsync<VerdictBar>(new() { ["Counts"] = new VerdictTally(6, 1, 1, 0, 0, 2) });

        Assert.Contains("aria-label=\"Of 10 citations: 6 supported, 1 partly supported, 1 not supported, 2 removed.\"", html);
        Assert.Contains("class=\"bg-heading h-full", html);
        Assert.Contains("width:20%", html);
        Assert.Contains("The citation was still not supported after the repair", html); // the glossary explains the legend

        string none = await RenderAsync<VerdictBar>(new() { ["Counts"] = new VerdictTally(6, 1, 1, 0, 0) });
        Assert.DoesNotContain("bg-heading", none);
    }

    private static RunMetrics Counted() => new()
    {
        RunId = "abcdef0123456789abcdef0123456789", CompletedUtc = "2026-12-05T10:00:00Z", Model = "mistral-large-latest",
        Included = 10, FullTextRetrieved = 7, FullTextShare = 0.7, StudiesCited = 8, StudiesCoded = 9, StudiesUncoded = 1, CodingKappa = 0.72,
        ScreeningKappa = 0.41, ScreenedTwice = 20, ScreeningAgreed = 19, SelfCheckPassed = 11, SelfCheckNotes = 1, SelfCheckFaults = 1,
        CitationsInitial = new VerdictCounts { Total = 40, Supported = 30 }, CitationsFinal = new VerdictCounts { Total = 40, Supported = 36 },
        InputTokens = 1_000_000, CachedInputTokens = 250_000, OutputTokens = 500_000,
        CostByStage = new() { ["screening"] = new StageCost { Seconds = 120 }, ["citation-check"] = new StageCost { Seconds = 300 } },
        CostByModel = new() { ["large"] = new StageCost { InputTokens = 1_000_000, CachedInputTokens = 250_000, OutputTokens = 500_000 } },
    };

    private static RunMetrics Old() => new() { RunId = "0123456789abcdef0123456789abcdef", CompletedUtc = "2026-10-01T10:00:00Z" };

    [Fact]
    public async Task TheQualityTableShowsEachRunsFiguresWithHelpAndDashesForAnOldRun()
    {
        string html = System.Net.WebUtility.HtmlDecode(await RenderAsync<MetricsQuality>(new() { ["Runs"] = new List<RunMetrics> { Old(), Counted() } }));

        Assert.Contains("<section id=\"quality\"", html);
        Assert.Equal(11, Count(html, "scope=\"col\""));
        Assert.Equal(3, Count(html, "scope=\"row\""));
        foreach (string key in new[] { "kappa", "pabak", "full-text", "supported", "thematic-synthesis", "self-check" })
            Assert.Contains(Glossary.Find(key)!.Explanation, html);
        // Newest first: the counted run, then the old one.
        int counted = html.IndexOf(">abcdef01<", StringComparison.Ordinal), old = html.IndexOf(">01234567<", StringComparison.Ordinal);
        Assert.True(counted > 0 && counted < old);
        string row = html[counted..old];
        foreach (string cell in new[] { ">mistral-large-latest<", ">0.41<", ">0.90<", ">70%<", ">75%<", ">90%<", ">80%<", ">0.72<", "title=\"11 checks passed, 1 note, 1 fault\">1<" })
            Assert.Contains(cell, row);
        string oldRow = html[old..html.IndexOf("</tbody>", StringComparison.Ordinal)];
        Assert.Equal(10, Count(oldRow, ">–<"));
        Assert.Contains("All 2 runs", html);
    }

    [Fact]
    public async Task TheEffortTableAddsTheCachedShareTheBusiestStageAndTheCostPerStudy()
    {
        var prices = new MetricsPrices { Currency = "USD", Models = { ["large"] = new ModelPrice { InputPerMillion = 2, CachedInputPerMillion = 1, OutputPerMillion = 6.5 } } };

        string html = System.Net.WebUtility.HtmlDecode(await RenderAsync<MetricsEffort>(new() { ["Runs"] = new List<RunMetrics> { Old(), Counted() }, ["Prices"] = prices }));

        Assert.Contains(">Cached input<", html);
        Assert.Contains(">Most call time<", html);
        Assert.Contains(">Cost per study<", html);
        Assert.Contains(">25%<", html);
        Assert.Contains(">citation-check (5.0 min)<", html);
        Assert.Contains(">$5.00<", html);
        Assert.Contains(">$0.50<", html);
        Assert.Contains("colspan=\"10\"", html);
        Assert.Contains("divides it by the included studies", html);

        string unpriced = await RenderAsync<MetricsEffort>(new() { ["Runs"] = new List<RunMetrics> { Counted() } });
        Assert.DoesNotContain("Cost per study", unpriced);
    }

    private static async Task<string> RenderAsync<T>(Dictionary<string, object?> parameters) where T : IComponent
    {
        var services = new ServiceCollection();
        services.AddLogging();
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters))).ToHtmlString());
    }

    private static async Task<string> RenderChartAsync(IReadOnlyList<RunMetrics> runs, bool grey)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<RunVerdictChart>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                ["Runs"] = runs, ["Grey"] = grey,
            }));
            return output.ToHtmlString();
        });
    }
}
