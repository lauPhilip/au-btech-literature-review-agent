using AuBtechReviewAgent.Components.Dashboard;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// "Check matches" on the review form (issue #1385), rendered to HTML as the server first sends it: the totals per string
// and database, a dash with its reason for a database that gave none, the warning for a string that finds next to
// nothing, the note that a total says nothing about fit, and the line when the strings changed after the check.
public class SearchHitsPanelTests
{
    private static SearchHitCheck Check()
    {
        var strings = new List<StringHits>
        {
            new("domain and shared knowledge", new SourceHits[] { new("openalex", "OpenAlex", 3), new("crossref", "Crossref", null, "not counted: 503") }, true),
            new("transactive memory", new SourceHits[] { new("openalex", "OpenAlex", 12345), new("crossref", "Crossref", 880) }, false),
        };
        return new SearchHitCheck(strings, SearchHits.Warning(strings));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task The_panel_shows_each_total_flags_next_to_nothing_and_never_guesses(bool withCheck, bool stale)
    {
        string html = await RenderAsync(new() { ["Check"] = withCheck ? Check() : null, ["Stale"] = stale });

        Assert.Contains(withCheck ? "Check again" : "Check matches", html);
        Assert.Contains("No model is used.", html);
        Assert.DoesNotContain("rounded", html);
        if (!withCheck)
        {
            Assert.DoesNotContain("<table", html);
            return;
        }
        Assert.Contains(">OpenAlex</th>", html);
        Assert.Contains(">12,345</td>", html);
        Assert.Contains("title=\"not counted: 503\">—</td>", html);
        Assert.Contains("(next to nothing)", html);
        Assert.Contains("The search string \"domain and shared knowledge\" finds next to nothing", html);
        Assert.Contains("a high number does not mean the studies fit", System.Text.RegularExpressions.Regex.Replace(html, @"\s+", " "));
        Assert.Contains("Your search strings changed after the check.", html);
    }

    private static async Task<string> RenderAsync(Dictionary<string, object?> parameters)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            System.Net.WebUtility.HtmlDecode((await renderer.RenderComponentAsync<SearchHitsPanel>(ParameterView.FromDictionary(parameters))).ToHtmlString()));
    }
}
