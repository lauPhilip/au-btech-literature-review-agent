using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The comparison pages under /compare (issue #629), through the whole app: each is routed, in the side list, the
/// sitemap and llms.txt, every link on this site resolves (and its #part exists), a link to another site is https, and
/// every page says the day its facts were checked. The overview's table links to every comparison page.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed partial class CompareTests : IDisposable
{
    private const string Site = "https://traceable.example.org";
    private readonly string _root = Path.Join(Path.GetTempPath(), "compare-pages-" + Guid.NewGuid().ToString("N"));

    private sealed class Host(string folder) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("MISTRAL_API_KEY", "server-key-for-the-compare-test");
            builder.UseSetting("Gallery:Folder", Path.Join(folder, "gallery"));
            builder.UseSetting("Metrics:Folder", folder);
            builder.UseSetting("Site:PublicUrl", Site);
        }
    }

    public void Dispose() => TestFolders.TryDelete(_root);

    public static TheoryData<string> Paths
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var page in Compare.Pages) data.Add(page.Path);
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task EachPageIsRoutedListedAndEveryLinkOnItResolves(string path)
    {
        using var host = new Host(_root);
        using var client = host.CreateClient();
        var page = Compare.Pages.Single(p => p.Path == path);

        string html = await client.GetStringAsync(path);
        Assert.Contains(page.Title, WebUtility.HtmlDecode(html));
        Assert.Contains($"rel=\"canonical\" href=\"{Site}{path}\"", html);
        Assert.Contains($"href=\"{path}\" aria-current=\"page\"", html);
        Assert.Contains($"<loc>{Site}{path}</loc>", await client.GetStringAsync("/sitemap.xml"));
        Assert.Contains($"]({Site}{path})", await client.GetStringAsync("/llms.txt"));

        string article = html[html.IndexOf("<article", StringComparison.Ordinal)..html.IndexOf("</article>", StringComparison.Ordinal)];
        Assert.Contains(Compare.Checked, WebUtility.HtmlDecode(article));
        var links = Href().Matches(article).Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)).Distinct().ToList();
        Assert.True(links.Count >= 2, $"only {links.Count} links on {path}");
        foreach (string link in links)
        {
            if (!link.StartsWith('/'))
            {
                Assert.StartsWith("https://", link);
                continue;
            }
            string[] parts = link.Split('#', 2);
            var response = await client.GetAsync(parts[0]);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{link} on {path} answered {(int)response.StatusCode}");
            if (parts.Length == 2)
                Assert.True((await response.Content.ReadAsStringAsync()).Contains($"id=\"{parts[1]}\"", StringComparison.Ordinal), $"{link} on {path}: no element with that id");
        }
    }

    [Fact]
    public async Task TheOverviewTableLinksToEveryComparisonAndAnUnknownOneIsNotFound()
    {
        using var host = new Host(_root);
        using var client = host.CreateClient();
        string html = await client.GetStringAsync(Compare.BasePath);
        string table = html[html.IndexOf("data-compare-tools", StringComparison.Ordinal)..html.IndexOf("</table>", StringComparison.Ordinal)];

        var linked = Href().Matches(table).Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(Compare.Pages.Skip(1).Select(p => p.Path), linked);
        Assert.Equal(Compare.Tools.Count - 1, Compare.Tools.Count(t => t.Path != null));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/compare/no-such-tool")).StatusCode);
    }

    [Fact]
    public void TheComparisonsHaveTheirOwnGroupInTheSideList()
    {
        var guides = Components.Layout.DocPage.GuidePages.Select(p => p.Href).ToList();
        var compare = Components.Layout.DocPage.ComparePages.Select(p => p.Href).ToList();

        Assert.Equal(Compare.Pages.Select(p => p.Path), compare);
        Assert.Empty(guides.Intersect(compare));
        Assert.Contains(GuideTenQuestions.Path, guides);
        Assert.All(Compare.Pages, p => Assert.StartsWith(Compare.BasePath, p.Path));
    }

    [GeneratedRegex("<a [^>]*href=\"([^\"]+)\"")] private static partial Regex Href();
}
