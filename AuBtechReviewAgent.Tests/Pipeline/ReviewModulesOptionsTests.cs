using AuBtechReviewAgent;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>The preview setting for modules being built, and sending a run to its own module's pages.</summary>
public class ReviewModulesOptionsTests
{
    private static IConfiguration Settings(params string[] preview) => new ConfigurationBuilder()
        .AddInMemoryCollection(preview.Select((key, i) => new KeyValuePair<string, string?>($"ReviewModules:Preview:{i}", key)))
        .Build();

    [Fact]
    public void APreviewIsReadOnlyInDevelopment()
    {
        var development = ReviewModulesOptions.From(Settings("multivocal"), isDevelopment: true);
        Assert.True(development.IsPreview("multivocal"));

        var production = ReviewModulesOptions.From(Settings("multivocal"), isDevelopment: false);
        Assert.False(production.IsPreview("multivocal"));
    }

    [Fact]
    public void AModuleWithAnAvailableCardCanAlwaysBeOpened()
    {
        var none = ReviewModulesOptions.From(Settings(), isDevelopment: false);
        Assert.True(none.CanOpen(ReviewModules.Find("systematic")!));
        Assert.True(none.CanOpen(ReviewModules.Find("multivocal")!)); // the Grey Literature Review card is on
    }

    [Fact]
    public void AReviewIsDescribedOnTheSiteOnlyWhenItsCardIsOnOrItsModuleIsInPreview()
    {
        var development = ReviewModulesOptions.From(Settings("multivocal"), isDevelopment: true);
        var production = ReviewModulesOptions.From(Settings("multivocal"), isDevelopment: false);

        Assert.True(development.Shows("multivocal"));
        Assert.False(production.Shows("multivocal")); // the model card and privacy page leave it out until the card is on
        Assert.True(production.Shows("grey"));        // an available card is always described
        Assert.True(production.Shows("systematic"));
        Assert.False(development.Shows("unknown"));
    }

    [Fact]
    public void ACardOfALiveModuleCanBePreviewedByItsOwnKey()
    {
        var development = ReviewModulesOptions.From(Settings("rapid"), isDevelopment: true);
        var production = ReviewModulesOptions.From(Settings("rapid"), isDevelopment: false);
        var rapid = ReviewMethods.Find("rapid")!;

        Assert.True(development.Shows("rapid"));
        Assert.True(development.IsPreview(rapid));
        Assert.False(development.Shows("living"));   // only the card named is opened, not its whole module
        Assert.False(production.Shows("rapid"));     // the card stays off in production
        Assert.True(ReviewMethods.RunsHere(rapid, development));
        Assert.False(ReviewMethods.RunsHere(rapid, production));
        Assert.False(ReviewMethods.RunsHere(rapid));
        Assert.Equal("rapid", ReviewMethods.AvailableOrDefault("rapid", development).Key);
        Assert.Equal("systematic", ReviewMethods.AvailableOrDefault("rapid", production).Key);
        Assert.False(ReviewMethods.RunsHere(ReviewMethods.Find("multivocal")!, ReviewModulesOptions.From(Settings("multivocal"), isDevelopment: true)));
    }

    [Fact]
    public void ARunOpensOnTheModuleThatMadeIt()
    {
        var runId = Guid.NewGuid();
        var mlrRun = new RunHeader(runId, "multivocal", "grey", DateTime.UtcNow);
        var slrRun = new RunHeader(runId, "systematic", "rapid", DateTime.UtcNow);

        Assert.Equal($"/mlr/{runId}", ReviewModules.ElsewhereFor(mlrRun, "systematic"));
        Assert.Equal($"/review/{runId}", ReviewModules.ElsewhereFor(slrRun, "multivocal"));
        Assert.Null(ReviewModules.ElsewhereFor(slrRun, "systematic"));
        Assert.Null(ReviewModules.ElsewhereFor(null, "systematic"));                                            // no such run
        Assert.Null(ReviewModules.ElsewhereFor(mlrRun with { Module = "unknown" }, "systematic"));              // unknown module: stay
    }
}
