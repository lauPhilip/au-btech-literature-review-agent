using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #774: only codes shaped like arXiv categories reach the arXiv query, written as arXiv writes them.</summary>
public class ArxivCategoriesTests
{
    [Theory]
    [InlineData("cs.SE")]
    [InlineData("math.CO")]
    [InlineData("hep-th")]
    [InlineData("astro-ph.GA")]
    [InlineData("cond-mat.mes-hall")]
    [InlineData("physics.acc-ph")]
    [InlineData("q-bio.NM")]
    public void RealCategoriesAreAccepted(string code) => Assert.True(ArxivCategories.IsValid(code));

    [Theory]
    [InlineData("")]
    [InlineData("cs.SE)")]
    [InlineData("cs.SE+OR+all:x")]
    [InlineData("cs.SE&max_results=1000")]
    [InlineData("all:quantum")]
    [InlineData("cs..SE")]
    [InlineData("1234")]
    public void AnythingElseIsRefused(string code) => Assert.False(ArxivCategories.IsValid(code));

    [Theory]
    [InlineData("cs.se", "cs.SE")]
    [InlineData("CS.AI", "cs.AI")]
    [InlineData("Cond-Mat.Mes-Hall", "cond-mat.mes-hall")]
    [InlineData("HEP-TH", "hep-th")]
    public void CodesAreWrittenAsArxivWritesThem(string given, string canonical) =>
        Assert.Equal(canonical, ArxivCategories.Canonical(given));

    [Fact]
    public void NormalizeDropsRepeatsAndInvalidCodesAndKeepsTheOrder()
    {
        var codes = ArxivCategories.Normalize(ArxivCategories.Split("cs.SE, cs.ai; cs.se  bad)code\ncs.LG"));

        Assert.Equal(new[] { "cs.SE", "cs.AI", "cs.LG" }, codes);
    }

    [Fact]
    public void TheQueryClauseJoinsTheCategoriesWithOr()
    {
        Assert.Equal("cat:cs.SE", ArxivCategories.QueryClause(new[] { "cs.SE" }));
        Assert.Equal("cat:cs.SE+OR+cat:cs.AI", ArxivCategories.QueryClause(new[] { "cs.SE", "cs.AI" }));
    }

    [Fact]
    public void TheCategoriesReadAsPlainEnglish()
    {
        Assert.Equal("", ArxivCategories.Natural(Array.Empty<string>()));
        Assert.Equal("cs.SE", ArxivCategories.Natural(new[] { "cs.SE" }));
        Assert.Equal("cs.SE or cs.AI", ArxivCategories.Natural(new[] { "cs.SE", "cs.AI" }));
        Assert.Equal("cs.SE, cs.AI and cs.LG", ArxivCategories.Natural(new[] { "cs.SE", "cs.AI", "cs.LG" }, "and"));
    }
}
