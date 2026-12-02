using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Embed:AllowedOrigins (who may frame the widget) and the headers that follow from it (issue #843).</summary>
public class EmbedOptionsTests
{
    private static EmbedOptions Read(ILogger? log, params string[] origins)
    {
        var values = origins.Select((o, i) => KeyValuePair.Create<string, string?>($"Embed:AllowedOrigins:{i}", o));
        return EmbedOptions.From(new ConfigurationBuilder().AddInMemoryCollection(values).Build(), log);
    }

    [Fact]
    public void NothingIsListedByDefaultSoTheWidgetIsOff()
    {
        var options = EmbedOptions.From(new ConfigurationBuilder().Build());
        Assert.Empty(options.Origins);
        Assert.False(options.Enabled);
    }

    [Theory]
    [InlineData("https://partner.example", "https://partner.example")]
    [InlineData("https://Partner.Example/", "https://partner.example")]
    [InlineData("https://partner.example:8443", "https://partner.example:8443")]
    [InlineData("http://localhost:5100", "http://localhost:5100")]
    [InlineData("https://localhost", "https://localhost")]
    public void AnExactOriginIsKept(string listed, string kept) => Assert.Equal(kept, EmbedOptions.Exact(listed));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("*")]
    [InlineData("https://*.example.org")]
    [InlineData("http://partner.example")]
    [InlineData("http://127.0.0.1:5100")]
    [InlineData("https://partner.example/page")]
    [InlineData("https://partner.example/?a=1")]
    [InlineData("https://partner.example#top")]
    [InlineData("https://user@partner.example")]
    [InlineData("https://partner.example:443")]
    [InlineData("ftp://partner.example")]
    [InlineData("partner.example")]
    [InlineData("https://partner.example; script-src *")]
    [InlineData("'self'")]
    [InlineData("null")]
    public void AnythingElseIsNotAnOrigin(string listed) => Assert.Null(EmbedOptions.Exact(listed));

    [Fact]
    public void BadEntriesAreLeftOutAndLoggedWhileGoodOnesStay()
    {
        var log = new LogCapture();
        var options = Read(log.CreateLogger("Startup"), "https://one.example", "https://*.bad.example", "https://one.example/", "https://two.example");
        Assert.Equal(new[] { "https://one.example", "https://two.example" }, options.Origins);
        Assert.True(options.Enabled);
        string logged = Assert.Single(log.Lines);
        Assert.Contains("Warning", logged);
        Assert.Contains("https://*.bad.example", logged);
    }

    [Fact]
    public void OnlyBadEntriesLeaveTheWidgetOff() => Assert.False(Read(null, "*", "http://example.org").Enabled);

    [Theory]
    [InlineData("/embed", true)]
    [InlineData("/embed/review", true)]
    [InlineData("/EMBED/review", true)]
    [InlineData("/embedded", false)]
    [InlineData("/review", false)]
    [InlineData("/", false)]
    public void TheWidgetsPagesAreUnderEmbed(string path, bool embed) => Assert.Equal(embed, EmbedOptions.IsEmbedPath(path));

    private static IHeaderDictionary HeadersFor(string path, EmbedOptions? embed)
    {
        var headers = new HeaderDictionary();
        SecurityHeaders.Apply(headers, isDevelopment: false, path, embed);
        return headers;
    }

    [Fact]
    public void EveryPageKeepsNoFramingWhenNothingIsListed()
    {
        foreach (string path in new[] { "/", "/review", "/embed/review" })
        {
            var headers = HeadersFor(path, new EmbedOptions(Array.Empty<string>()));
            Assert.Contains("frame-ancestors 'none'", headers["Content-Security-Policy"].ToString());
            Assert.Equal("DENY", headers["X-Frame-Options"].ToString());
        }
    }

    [Fact]
    public void TheWidgetsPagesNameTheListedSitesAndSendNoXFrameOptions()
    {
        var embed = new EmbedOptions(new[] { "https://one.example", "https://two.example:8443" });
        var headers = HeadersFor("/embed/review", embed);
        string csp = headers["Content-Security-Policy"].ToString();
        Assert.Contains("frame-ancestors 'self' https://one.example https://two.example:8443", csp);
        Assert.DoesNotContain("frame-ancestors 'none'", csp);
        Assert.False(headers.ContainsKey("X-Frame-Options"));
        // The rest of the policy is the site's strict one.
        Assert.Contains("script-src 'self'", csp);
        Assert.Contains("connect-src 'self'", csp);
        Assert.Contains("object-src 'none'", csp);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/review")]
    [InlineData("/review/0b6b1f0e-0000-0000-0000-000000000000")]
    [InlineData("/api/v1/reviews")]
    [InlineData("/embedded")]
    public void EveryOtherPageStaysUnframableEvenWithSitesListed(string path)
    {
        var headers = HeadersFor(path, new EmbedOptions(new[] { "https://one.example" }));
        Assert.Contains("frame-ancestors 'none'", headers["Content-Security-Policy"].ToString());
        Assert.DoesNotContain("one.example", headers["Content-Security-Policy"].ToString());
        Assert.Equal("DENY", headers["X-Frame-Options"].ToString());
    }

    [Fact]
    public void TheDefaultPolicyIsUnchanged() =>
        Assert.EndsWith("frame-ancestors 'none'", SecurityHeaders.ContentSecurityPolicy(isDevelopment: false));
}
