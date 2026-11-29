using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>The gallery pages served by the whole app: the catalogue, one report as it prints, hidden entries.</summary>
[Collection(ApiCollection.Name)]
public sealed class GalleryPagesTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "gallery-pages-" + Guid.NewGuid().ToString("N"));
    private string GalleryFolder => Path.Join(_root, "gallery");

    private sealed class Host(string folder, string hidden = "") : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("MISTRAL_API_KEY", "server-key-for-the-gallery-test");
            builder.UseSetting("Gallery:Folder", folder);
            if (hidden.Length > 0) builder.UseSetting("Gallery:HiddenIds:0", hidden);
        }
    }

    public void Dispose() => TestFolders.TryDelete(_root);

    private async Task<GalleryEntry> AddedEntryAsync(string title)
    {
        var runs = new RunStore(Path.Join(_root, "workspace"));
        var gallery = new GalleryStore(new GalleryOptions { Folder = GalleryFolder }, _root, runs);
        var (id, key) = await GalleryStoreTests.FinishedRunAsync(runs, "AI in schools", new[] { "How is AI used in schools?" }, title);
        return (await gallery.AddAsync(id, key, consent: true)).Entry!;
    }

    [Fact]
    public async Task TheCatalogueListsAnEntryAsTextWithTheSiteCsp()
    {
        var entry = await AddedEntryAsync("AI <script>alert(1)</script> in schools");
        using var host = new Host(GalleryFolder);
        using var client = host.CreateClient();

        var page = await client.GetAsync("/gallery");
        page.EnsureSuccessStatusCode();
        string html = await page.Content.ReadAsStringAsync();
        Assert.Contains($"/gallery/{entry.Id}", html);
        Assert.Contains("AI &lt;script&gt;alert(1)&lt;/script&gt; in schools", html);
        Assert.DoesNotContain("<script>alert(1)", html);
        Assert.Contains("How is AI used in schools?", html);
        Assert.Contains("Teacher workload", html);
        Assert.Contains("Each review is in the gallery once.", html);
        Assert.Contains("script-src 'self'", page.Headers.GetValues("Content-Security-Policy").Single());

        string filtered = await client.GetStringAsync("/gallery?type=systematic&sort=title");
        Assert.Contains($"/gallery/{entry.Id}", filtered);
    }

    [Fact]
    public async Task AnEntryReadsAsATopicPageTitledToItsQuestion()
    {
        var entry = await AddedEntryAsync("AI <script>alert(1)</script> in schools");
        using var host = new Host(GalleryFolder);
        using var client = host.CreateClient();
        string html = await client.GetStringAsync($"/gallery/{entry.Id}");

        // Issue #633: the title and the one h1 are the research question; the report's own title is a second-level heading.
        Assert.Matches("<title>How is AI used in schools\\?[^<]*</title>", html);
        Assert.Single(Regex.Matches(html, "<h1[ >]"));
        Assert.Matches("<h1[^>]*>How is AI used in schools\\?</h1>", html);
        Assert.Contains("Report: AI &lt;script&gt;alert(1)&lt;/script&gt; in schools", html);
        Assert.Contains("data-topic-counts", html);
        Assert.Matches("Studies included</dt><dd[^>]*>7</dd>", html);
        Assert.Contains("data-topic-themes", html);
        Assert.Contains("Teacher workload", html);
        Assert.Contains("\"name\":\"How is AI used in schools?\"", html);
        Assert.DoesNotContain("<script>alert(1)", html);
    }

    [Fact]
    public async Task AnEntryShowsOnlyThePrintedReportAndHowItWasMade()
    {
        var entry = await AddedEntryAsync("AI <script>alert(1)</script> in schools");
        using var host = new Host(GalleryFolder);
        using var client = host.CreateClient();

        var page = await client.GetAsync($"/gallery/{entry.Id}");
        page.EnsureSuccessStatusCode();
        string html = await page.Content.ReadAsStringAsync();
        Assert.Contains("How this was made", html);
        // The same layout as the review output page: A4 sheets on a desk, the front page, the contents and the check panel.
        Assert.Contains("paper-desk", html);
        Assert.Contains("data-paged-sheet", html);
        Assert.Contains("data-front-page", html);
        Assert.Contains("data-report-contents", html);
        Assert.Contains("Citation check", html);
        Assert.DoesNotContain("ui-print-view", html);
        Assert.DoesNotContain("id=\"download-panel-title\"", html);
        Assert.DoesNotContain("Edit the text", html);
        Assert.Contains($"/gallery/{entry.Id}/v/1#", html);
        Assert.Contains("AI &lt;script&gt;alert(1)&lt;/script&gt; in schools", html);
        Assert.DoesNotContain("<script>alert(1)", html);
        // The run's own actions and its links into the run folder are not part of the gallery's view.
        Assert.DoesNotContain("Download archive", html);
        Assert.DoesNotContain("Add to the gallery?", html);
        Assert.DoesNotContain("/api/workspace/", html);
        Assert.Contains($"run {entry.RunId}", html);
    }

    [Fact]
    public async Task EachVersionHasItsOwnAddressAndTwoCanBeCompared()
    {
        var runs = new RunStore(Path.Join(_root, "workspace"));
        var gallery = new GalleryStore(new GalleryOptions { Folder = GalleryFolder }, _root, runs);
        var first = await GalleryStoreTests.FinishedRunAsync(runs, "AI in schools", new[] { "How is AI used?" }, "The first version");
        var second = await GalleryStoreTests.FinishedRunAsync(runs, "AI in schools", new[] { "How is AI used?" }, "The <b>second</b> version");
        var entry = (await gallery.AddAsync(first.Id, first.Key, consent: true)).Entry!;
        await gallery.AddAsync(second.Id, second.Key, consent: true);
        using var host = new Host(GalleryFolder);
        using var client = host.CreateClient();

        string newest = await client.GetStringAsync($"/gallery/{entry.Id}");
        Assert.Contains("The &lt;b&gt;second&lt;/b&gt; version", newest);
        Assert.Contains("data-gallery-versions", newest);
        Assert.Contains($"href=\"/gallery/{entry.Id}/v/1\"", newest);
        Assert.Matches($"rel=\"canonical\" href=\"[^\"]*/gallery/{entry.Id}\"", newest);

        string older = await client.GetStringAsync($"/gallery/{entry.Id}/v/1");
        Assert.Contains("The first version", older);
        Assert.Contains("data-older-version", older);
        Assert.Contains($"run {first.Id}", older);
        Assert.Matches($"rel=\"canonical\" href=\"[^\"]*/gallery/{entry.Id}/v/1\"", older);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/gallery/{entry.Id}/v/3")).StatusCode);

        string compare = await client.GetStringAsync($"/gallery/{entry.Id}/compare?from=1&to=2");
        Assert.Contains("data-gallery-compare", compare);
        Assert.Contains("Citations checked", compare);
        Assert.Contains("noindex", compare);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/gallery/{entry.Id}/compare?from=1&to=9")).StatusCode);
    }

    [Fact]
    public async Task AHiddenOrUnknownEntryIsNotFound()
    {
        var entry = await AddedEntryAsync("A hidden review");
        using var host = new Host(GalleryFolder, hidden: entry.Id);
        using var client = host.CreateClient();

        Assert.DoesNotContain(entry.Id, await client.GetStringAsync("/gallery"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/gallery/{entry.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/gallery/000000000000")).StatusCode);
    }

    [Fact]
    public async Task AnEntryOfAReviewWhoseCardIsNotShownStaysOutOfSight()
    {
        var entry = await AddedEntryAsync("A multivocal review");
        // The same entry, as if a multivocal run had made it: that card is still "coming soon" in production.
        string path = Path.Join(GalleryFolder, entry.Id, GalleryEntry.FileName);
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(entry with { Module = "multivocal", Card = "multivocal" }));
        using var host = new Host(GalleryFolder);
        using var client = host.CreateClient();

        Assert.DoesNotContain(entry.Id, await client.GetStringAsync("/gallery"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/gallery/{entry.Id}")).StatusCode);
    }

    [Fact]
    public void TheConsentSaysWhatIsPublishedAndThatItCanBeWithdrawn()
    {
        string text = string.Join(" ", GalleryText.Consent(7));
        Assert.Contains("as it prints", text);
        Assert.Contains("quotes", text);
        Assert.Contains("public", text);
        Assert.Contains("research questions will be visible", text);
        Assert.Contains("withdraw it at any time", text);
        Assert.Contains("7 days", text);
    }
}
