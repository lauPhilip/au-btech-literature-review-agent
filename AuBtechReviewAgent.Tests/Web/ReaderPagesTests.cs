using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The page that defines a traceable literature review (issue #630) and the site's citation numbers (issue #620),
/// through the whole app: each is routed, in the sitemap and llms.txt, every link on it resolves, and the numbers page
/// draws the figures of the stored metric lines, never a multivocal run, and says so plainly when there are none.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed partial class ReaderPagesTests : IDisposable
{
    private const string Site = "https://traceable.example.org";
    private readonly string _root = Path.Join(Path.GetTempPath(), "reader-pages-" + Guid.NewGuid().ToString("N"));

    private sealed class Host(string folder) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("MISTRAL_API_KEY", "server-key-for-the-reader-pages-test");
            builder.UseSetting("Metrics:Folder", folder);
            builder.UseSetting("Gallery:Folder", Path.Join(folder, "gallery"));
            builder.UseSetting("Site:PublicUrl", Site);
        }
    }

    public void Dispose() => TestFolders.TryDelete(_root);

    public static TheoryData<string> Paths => new() { TraceableReview.Path, CitationNumbersText.Path };

    private void WriteLines(params string[] lines)
    {
        Directory.CreateDirectory(_root);
        File.WriteAllLines(Path.Join(_root, "runs.jsonl"), lines);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task EachPageIsRoutedListedAndEveryLinkOnItResolves(string path)
    {
        using var host = new Host(_root);
        using var client = host.CreateClient();
        var page = Guides.All.Single(g => g.Path == path);

        string html = await client.GetStringAsync(path);
        Assert.Contains(page.Title, WebUtility.HtmlDecode(html));
        Assert.Contains($"rel=\"canonical\" href=\"{Site}{path}\"", html);
        Assert.Contains($"href=\"{path}\" aria-current=\"page\"", html);
        Assert.Contains($"<loc>{Site}{path}</loc>", await client.GetStringAsync("/sitemap.xml"));
        Assert.Contains($"]({Site}{path})", await client.GetStringAsync("/llms.txt"));

        string article = html[html.IndexOf("<article", StringComparison.Ordinal)..html.IndexOf("</article>", StringComparison.Ordinal)];
        foreach (string link in Href().Matches(article).Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)).Distinct())
        {
            Assert.StartsWith("/", link);
            string[] parts = link.Split('#', 2);
            var response = await client.GetAsync(parts[0]);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{link} on {path} answered {(int)response.StatusCode}");
            if (parts.Length == 2)
                Assert.True((await response.Content.ReadAsStringAsync()).Contains($"id=\"{parts[1]}\"", StringComparison.Ordinal), $"{link} on {path}: no element with that id");
        }
    }

    [Fact]
    public async Task TheDefinitionLinksTheStartPageAndTheNumbers()
    {
        using var host = new Host(_root);
        string html = await host.CreateClient().GetStringAsync(TraceableReview.Path);

        Assert.Contains("href=\"/\"", html);
        Assert.Contains($"href=\"{CitationNumbersText.Path}\"", html);
        Assert.Contains("id=\"standard\"", html);
    }

    [Fact]
    public async Task WithNoRunsTheNumbersPageSaysSoPlainly()
    {
        using var host = new Host(_root);
        string html = await host.CreateClient().GetStringAsync(CitationNumbersText.Path);

        Assert.Contains("data-numbers-empty", html);
        Assert.Contains(CitationNumbersText.Empty, html);
        Assert.DoesNotContain("data-numbers-verdicts", html);
        Assert.DoesNotContain("data-numbers-quarters", html);
    }

    [Fact]
    public async Task TheNumbersPageDrawsTheStoredLinesAndLeavesMultivocalRunsOut()
    {
        WriteLines(
            CitationNumbersTests.Line("2026-09-15T08:00:00Z", "mistral-medium-2508", 7, supported: 20, partly: 3, not: 1),
            CitationNumbersTests.Line("2026-11-20T08:00:00Z", "mistral-medium-2508", 9, supported: 30, partly: 0, not: 2, unverifiable: 1, removed: 2),
            CitationNumbersTests.Line("2026-11-21T08:00:00Z", "multivocal-model-x", 40, supported: 80, partly: 10, not: 5, type: "multivocal"));
        using var host = new Host(_root);
        string html = WebUtility.HtmlDecode(await host.CreateClient().GetStringAsync(CitationNumbersText.Path));

        Assert.DoesNotContain("data-numbers-empty", html);
        Assert.Contains("data-numbers-verdicts", html);
        // 57 citations in two systematic runs: 50 supported (88%), 3 partly (5%), 3 not supported (5%), 1 not confirmed (2%).
        Assert.Matches(@"Citations checked</dt><dd[^>]*>57</dd>", html);
        Assert.Matches(@"Studies included</dt><dd[^>]*>16</dd>", html);
        Assert.Matches(@"Partly supported</th><td[^>]*>3</td><td[^>]*>5%</td>", html);
        Assert.Matches(@"Supported</th><td[^>]*>50</td><td[^>]*>88%</td>", html);
        Assert.Contains("2 citations removed by the repair", html);
        Assert.Contains("2026 Q4", html);
        Assert.Contains("2026 Q3", html);
        Assert.Contains("mistral-medium-2508", html);
        Assert.DoesNotContain("multivocal-model-x", html);
    }

    [GeneratedRegex("<a [^>]*href=\"([^\"]+)\"")] private static partial Regex Href();
}
