using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #798: a browser that meets an error status gets a page for it, under the same status, while a client that does
/// not ask for HTML (the API, the MCP server, a script) keeps the bare status, and a POST is never shown a page.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ErrorPagesTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "error-pages-" + Guid.NewGuid().ToString("N"));

    private sealed class Host(string folder) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("MISTRAL_API_KEY", "server-key-for-the-error-pages-test");
            builder.UseSetting("Metrics:Folder", folder);
            builder.UseSetting("Gallery:Folder", Path.Join(folder, "gallery"));
        }
    }

    public void Dispose() => TestFolders.TryDelete(_root);

    private static HttpRequestMessage Get(string path, string accept)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Accept.Add(MediaTypeWithQualityHeaderValue.Parse(accept));
        return request;
    }

    [Theory]
    [InlineData("/no-such-page-at-all")]
    [InlineData("/api/workspace/00000000-0000-0000-0000-000000000001/archive")] // a download of a run that is gone
    public async Task ABrowserGetsAPageForAMissingAddressUnderItsStatus(string path)
    {
        using var host = new Host(_root);
        using var request = Get(path, "text/html");
        var response = await host.CreateClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("Error 404", html);
        Assert.Contains("This page does not exist", html);
        Assert.Contains("noindex", html);
    }

    [Fact]
    public async Task AClientThatDoesNotAskForHtmlAndAPostKeepTheBareStatus()
    {
        using var host = new Host(_root);
        var client = host.CreateClient();

        using var jsonRequest = Get("/no-such-page-at-all", "application/json");
        var json = await client.SendAsync(jsonRequest);
        Assert.Equal(HttpStatusCode.NotFound, json.StatusCode);
        Assert.DoesNotContain("<html", await json.Content.ReadAsStringAsync());

        using var post = new HttpRequestMessage(HttpMethod.Post, "/no-such-page-at-all") { Content = new StringContent("x") };
        post.Headers.Accept.Add(MediaTypeWithQualityHeaderValue.Parse("text/html"));
        Assert.DoesNotContain("<html", await (await client.SendAsync(post)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task EachStatusPageSaysWhatHappenedAndAServerFaultShowsItsRequestId()
    {
        using var host = new Host(_root);
        var client = host.CreateClient();

        string busy = WebUtility.HtmlDecode(await client.GetStringAsync("/error/503"));
        Assert.Contains("The site is busy or being updated", busy);
        Assert.Contains("Request ID:", busy);
        Assert.Contains("Report the problem", busy);

        string tooMany = WebUtility.HtmlDecode(await client.GetStringAsync("/error/429"));
        Assert.Contains("Too many requests at once", tooMany);
        Assert.DoesNotContain("Request ID:", tooMany);
        Assert.Contains("href=\"/review\"", tooMany);
    }

    [Fact]
    public void ACodeWithoutItsOwnPageGetsTheGeneralOneForItsClass()
    {
        Assert.Equal("This page does not exist", ErrorPages.For(404).Heading);
        Assert.Equal("Something went wrong on the server", ErrorPages.For(599).Heading);
        Assert.Equal(599, ErrorPages.For(599).Code);
        Assert.Equal("The request could not be answered", ErrorPages.For(418).Heading);
        Assert.True(ErrorPages.ShowsRequestId(500));
        Assert.False(ErrorPages.ShowsRequestId(404));
        Assert.True(SiteSeo.IsNoIndexPath("/error/404"));
    }

    [Theory]
    [InlineData("GET", "text/html,application/xhtml+xml", true)]
    [InlineData("HEAD", "text/html", true)]
    [InlineData("GET", "application/json", false)]
    [InlineData("GET", "", false)]
    [InlineData("POST", "text/html", false)]
    public void OnlyABrowsersGetOrHeadIsShownAPage(string method, string accept, bool shown)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Headers.Accept = accept;
        Assert.Equal(shown, ErrorPages.Applies(context.Request));
    }
}
