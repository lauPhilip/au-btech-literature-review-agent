using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
using Xunit.Abstractions;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The guides under /guides (issues #631, #632), through the whole app: each is routed, listed in the sitemap and
/// llms.txt, every link on it resolves (and its #part exists on the page it points to), and the guide on verifying
/// citations ends with one gallery review's checks, or says plainly that the gallery has none.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed partial class GuidePagesTests(ITestOutputHelper output) : IDisposable
{
    private const string Site = "https://traceable.example.org";
    private readonly string _root = Path.Join(Path.GetTempPath(), "guide-pages-" + Guid.NewGuid().ToString("N"));
    private string GalleryFolder => Path.Join(_root, "gallery");

    private sealed class Host(string folder) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("MISTRAL_API_KEY", "server-key-for-the-guide-test");
            builder.UseSetting("Gallery:Folder", folder);
            builder.UseSetting("Site:PublicUrl", Site);
        }
    }

    public void Dispose() => TestFolders.TryDelete(_root);

    public static TheoryData<string> Paths => new() { GuideVerifyCitations.Path, GuideTenQuestions.Path };

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task EachGuideIsRoutedListedInTheSitemapAndInLlmsTxt(string path)
    {
        using var host = new Host(GalleryFolder);
        using var client = host.CreateClient();
        var guide = Guides.All.Single(g => g.Path == path);

        string html = await client.GetStringAsync(path);
        Assert.Contains("<h1", html);
        Assert.Contains(WebUtility.HtmlEncode(guide.Title), html);
        Assert.Contains($"rel=\"canonical\" href=\"{Site}{path}\"", html);
        Assert.Contains($"href=\"{path}\" aria-current=\"page\"", html);
        Assert.Contains($"<loc>{Site}{path}</loc>", await client.GetStringAsync("/sitemap.xml"));
        Assert.Contains($"]({Site}{path})", await client.GetStringAsync("/llms.txt"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/guides/no-such-guide")).StatusCode);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task EveryLinkOnAGuideResolvesAndItsPartExists(string path)
    {
        await AddedEntryAsync("Feedback in schools");
        using var host = new Host(GalleryFolder);
        using var client = host.CreateClient();
        string html = await client.GetStringAsync(path);
        string article = html[html.IndexOf("<article", StringComparison.Ordinal)..html.IndexOf("</article>", StringComparison.Ordinal)];

        var links = Href().Matches(article).Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)).Distinct().ToList();
        Assert.True(links.Count >= 3, $"only {links.Count} links on {path}");
        foreach (string link in links)
        {
            if (link.StartsWith("https://", StringComparison.Ordinal))
            {
                Assert.StartsWith(SiteSeo.RepositoryUrl, link);
                continue;
            }
            Assert.StartsWith("/", link);
            string[] parts = link.Split('#', 2);
            var response = await client.GetAsync(parts[0]);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{link} on {path} answered {(int)response.StatusCode}");
            if (parts.Length == 2)
                Assert.True((await response.Content.ReadAsStringAsync()).Contains($"id=\"{parts[1]}\"", StringComparison.Ordinal), $"{link} on {path}: no element with that id");
        }
    }

    [Fact]
    public void EveryParagraphOfTheGuidesIsPlainEnglish()
    {
        var example = GuideExample.Paragraphs(new GalleryEntry
        {
            Identified = 120, Included = 7, References = 7,
            Citations = new CitationShares { Checked = 30, Supported = 24, Partly = 3, NotSupported = 1, Unverifiable = 2 },
        });
        var texts = Guides.All.SelectMany(g => g.Sections.SelectMany(s => s.Paragraphs).Prepend(g.Lead).Prepend(g.Description))
            .Select(Guides.PlainText)
            .Concat(example).Append(GuideExample.Empty).Append(GuideExample.Intro)
            .ToList();

        var scored = texts.Select(t => (Text: t, Score: ReadingEase.Score(t)!.Value)).ToList();
        var lowest = scored.MinBy(x => x.Score);
        output.WriteLine($"{scored.Count} paragraphs; the lowest scores {lowest.Score:F1}: {lowest.Text}");
        var hard = scored.Where(x => x.Score < ReadingEase.Minimum).Select(x => $"{x.Score:F1}: {x.Text}").ToList();
        Assert.True(hard.Count == 0, "Paragraphs below 60:\n" + string.Join("\n", hard));
    }

    [Fact]
    public void ALinkIsWrittenOnlyToThisSiteOrToAnHttpsAddress()
    {
        Assert.Equal(new (string, string?)[] { ("See the ", null), ("model card", "/model-card#steps"), (".", null) },
            Guides.Parts("See the [model card](/model-card#steps)."));
        Assert.Single(Guides.Parts("[x](javascript:alert(1)) and [y](http://example.org)"));
        Assert.Equal("See the model card.", Guides.PlainText("See the [model card](/model-card)."));
        Assert.All(Guides.All, g => Assert.All(g.Sections, s => Assert.Matches("^[a-z]+$", s.Id)));
    }

    [Fact]
    public async Task WithAnEmptyGalleryTheGuideSaysSoPlainly()
    {
        using var host = new Host(GalleryFolder);
        string html = await host.CreateClient().GetStringAsync(GuideVerifyCitations.Path);

        Assert.Contains("data-guide-example-empty", html);
        Assert.Contains(WebUtility.HtmlEncode(GuideExample.Empty), html);
        Assert.DoesNotContain("data-guide-example>", html);
    }

    [Fact]
    public async Task TheGuideShowsTheChecksOfOneGalleryReviewAsText()
    {
        var entry = await AddedEntryAsync("Feedback <b>in</b> schools](/evil)");
        using var host = new Host(GalleryFolder);
        string html = await host.CreateClient().GetStringAsync(GuideVerifyCitations.Path);

        Assert.Contains("data-guide-example", html);
        Assert.Contains($"href=\"/gallery/{entry.Id}\"", html);
        Assert.Contains("Feedback &lt;b&gt;in&lt;/b&gt; schools](/evil)", html);
        Assert.DoesNotContain("href=\"/evil\"", html);
        Assert.Contains("The check read 30 citations against the studies they cite. Of these, 24 were supported, 3 were partly supported and 1 was not supported.", WebUtility.HtmlDecode(html));
        Assert.Contains("For 2 citations, the quote behind the verdict was not found in the text", html);
        Assert.Contains("It found 120 records and included 7 studies after screening.", html);
        Assert.DoesNotContain("data-guide-example-empty", html);
    }

    [Fact]
    public void TheExampleIsASystematicReviewWithRecordedVerdicts()
    {
        var modules = new ReviewModulesOptions();
        var verdicts = new CitationShares { Checked = 10, Supported = 9, Partly = 1 };
        var older = new GalleryEntry { Id = "aaaaaaaaaaaa", Module = "systematic", Card = "systematic", AddedUtc = new DateTime(2026, 11, 1), Citations = verdicts };
        var newer = older with { Id = "bbbbbbbbbbbb", AddedUtc = new DateTime(2026, 11, 20) };
        var noVerdicts = older with { Id = "cccccccccccc", AddedUtc = new DateTime(2026, 11, 25), Citations = new CitationShares { Checked = 10 } };
        var grey = older with { Id = "dddddddddddd", Module = "multivocal", Card = "grey", AddedUtc = new DateTime(2026, 11, 28) };

        Assert.Equal("bbbbbbbbbbbb", GuideExample.Pick(new[] { older, newer, noVerdicts, grey }, modules)?.Id);
        Assert.Null(GuideExample.Pick(new[] { noVerdicts, grey }, modules));
        Assert.Null(GuideExample.Pick(Array.Empty<GalleryEntry>(), modules));
    }

    /// <summary>A finished systematic run with recorded verdicts, added to the gallery with its owner's consent.</summary>
    private async Task<GalleryEntry> AddedEntryAsync(string title)
    {
        var runs = new RunStore(Path.Join(_root, "workspace"));
        var gallery = new GalleryStore(new GalleryOptions { Folder = GalleryFolder }, _root, runs);
        var (id, key) = await GalleryStoreTests.FinishedRunAsync(runs, "Feedback in schools", new[] { "How is feedback given?" }, title);
        string ledger = Path.Join(runs.FolderOf(id), GallerySnapshot.LedgerFile);
        var state = JsonSerializer.Deserialize<ReviewState>(File.ReadAllText(ledger))!;
        state.Stats = new ReviewStats
        {
            Included = 7, TotalIdentified = 120, ThemesIdentified = 2, CitationsChecked = 30,
            CitationsSupported = 24, CitationsPartiallySupported = 3, CitationsNotSupported = 1, CitationsUnverifiable = 2,
        };
        File.WriteAllText(ledger, JsonSerializer.Serialize(state));
        return (await gallery.AddAsync(id, key, consent: true)).Entry!;
    }

    [GeneratedRegex("<a [^>]*href=\"([^\"]+)\"")] private static partial Regex Href();
}
