using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #774: the input guard refuses a code that is not an arXiv category and keeps the valid ones as arXiv writes them.</summary>
public class ArxivCategoryGuardTests
{
    private static ReviewRequest Request(params string[] categories) =>
        new("agent loops", "", "Agent architecture", "", 5, ArxivCategories: categories);

    [Fact]
    public void ValidCategoriesAreKeptCanonicalAndWithoutRepeats()
    {
        var check = ReviewInputGuard.Check(Request("cs.se", "cs.AI", "CS.SE", " "));

        Assert.True(check.IsValid);
        Assert.Equal(new[] { "cs.SE", "cs.AI" }, check.Request.ArxivCategories);
    }

    [Fact]
    public void ACodeOfAnotherShapeIsAnError()
    {
        var check = ReviewInputGuard.Check(Request("cs.SE", "cs.AI)+OR+all:x"));

        Assert.False(check.IsValid);
        Assert.Contains(check.Errors, e => e.Contains("cs.AI)+OR+all:x") && e.Contains("not an arXiv subject category"));
    }

    [Fact]
    public void MoreThanTheLimitIsAnError()
    {
        var codes = Enumerable.Range(0, ArxivCategories.Max + 1).Select(i => $"cs.{(char)('A' + i)}{(char)('A' + i)}").ToArray();

        var check = ReviewInputGuard.Check(Request(codes));

        Assert.Contains(check.Errors, e => e.Contains($"the limit is {ArxivCategories.Max}"));
    }

    [Fact]
    public void NoCategoriesLeaveTheRequestAsItWas()
    {
        var check = ReviewInputGuard.Check(new ReviewRequest("agent loops", "", "Agent architecture", "", 5));

        Assert.True(check.IsValid);
        Assert.Null(check.Request.ArxivCategories);
    }
}
