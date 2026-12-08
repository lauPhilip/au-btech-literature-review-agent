using AuBtechReviewAgent.Components.Dashboard;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #787: the New review form has a field for the arXiv categories of #774, in Advanced options, shown only while
/// arXiv is ticked. It is kept in the draft and the pre-fill, sent with the run, and named on the run page.
/// </summary>
public class ArxivCategoriesFieldTests
{
    private static readonly IReadOnlyDictionary<string, bool> OpenSourcesOnly =
        SourceCatalog.All.ToDictionary(s => s.Key, s => s.KeyKind == SourceKeyKind.None);

    [Fact]
    public async Task TheFieldShowsWhileArxivIsTickedAndSaysWhatItWillSearch()
    {
        string html = await RenderAsync(new UiStateContainer { ArxivCategoriesText = "cs.SE, cs.AI" });

        Assert.Contains("<label for=\"f-arxiv-categories\" class=\"ui-label\">arXiv categories <span class=\"font-normal text-muted\">(optional)</span></label>", html);
        Assert.Contains("value=\"cs.SE, cs.AI\"", html);
        Assert.Contains("placeholder=\"e.g. cs.SE, cs.AI\"", html);
        Assert.Contains("aria-describedby=\"h-arxiv-categories\"", html);
        Assert.Contains("<div id=\"h-arxiv-categories\"", html);
        Assert.Contains("arXiv is searched only in cs.SE or cs.AI. The other databases are not limited.", html);
        Assert.DoesNotContain("aria-invalid", html);
        Assert.DoesNotContain("rounded", html);
    }

    [Fact]
    public async Task WithoutArxivTheFieldIsGone()
    {
        var unticked = new UiStateContainer();
        unticked.SelectedSources.Remove("arxiv");

        Assert.DoesNotContain("f-arxiv-categories", await RenderAsync(unticked));
        Assert.DoesNotContain("f-arxiv-categories", await RenderAsync(new UiStateContainer(), available: false));
    }

    [Fact]
    public async Task AGuardErrorMarksTheField()
    {
        var check = ReviewInputGuard.Check(Request("cs.SE", "drop table"));
        Assert.False(check.IsValid);

        string html = await RenderAsync(new UiStateContainer { ArxivCategoriesText = "cs.SE, drop table" }, check: check);

        Assert.Contains("id=\"f-arxiv-categories\" type=\"text\" aria-describedby=\"h-arxiv-categories\" aria-invalid=\"true\"", html);
        Assert.Equal("true", FieldHelp.Invalid(check, ArxivCategoriesField.ErrorPrefix));
    }

    [Fact]
    public async Task TheCriteriaPanelKeepsItsHeightWithoutTheField()
    {
        // A row under the database chips pushed New review 100 px past a 1366 x 768 screen, so the field lives in Advanced options.
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new UiStateContainer());
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<CriteriaPanel>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["SourceAvailability"] = OpenSourcesOnly }))).ToHtmlString());

        Assert.DoesNotContain("f-arxiv-categories", html);
    }

    [Theory]
    [InlineData("cs.SE", "drop!")]
    [InlineData("cs.SE", "cs.AI", "cs.LG", "cs.CL", "cs.CV", "cs.HC", "cs.CY", "cs.DL", "cs.IR")]
    public void EveryCategoryErrorStartsWithThePrefixTheFormLooksFor(params string[] codes)
    {
        var check = ReviewInputGuard.Check(Request(codes));

        Assert.NotEmpty(check.Errors);
        Assert.All(check.Errors, e => Assert.StartsWith(ArxivCategoriesField.ErrorPrefix, e, StringComparison.Ordinal));
        Assert.Contains(check.Errors, e => e.Contains($"the limit is {ArxivCategories.Max}") || e.Contains("is not an arXiv subject category"));
    }

    [Theory]
    [InlineData("", "Empty searches all of arXiv. Codes such as cs.SE, separated by commas; at most 8.")]
    [InlineData("  ", "Empty searches all of arXiv. Codes such as cs.SE, separated by commas; at most 8.")]
    [InlineData("cs.se", "arXiv is searched only in cs.SE. The other databases are not limited.")]
    [InlineData("cs.SE; math.co cs.SE", "arXiv is searched only in cs.SE or math.CO. The other databases are not limited.")]
    public void TheHelpSaysWhatTheFieldWillDo(string text, string help) => Assert.Equal(help, ArxivCategoriesField.Help(text));

    [Fact]
    public void ThePageKeepsSendsAndShowsTheCategories()
    {
        string? page = PageSource.Read("Home");
        if (page == null) return; // not run from the repository (packaged tests)

        // The draft and the pre-fill keep the field; an old draft without it reads as empty.
        Assert.Contains("string? ArxivCategories = null, string? ExtractionFields = null, QuestionFrame? Frame = null);", page);
        Assert.Contains("researchQuestionsText, State.ArxivCategoriesText, State.ExtractionFields, State.QuestionFrame());", page);
        Assert.Contains("State.ArxivCategoriesText = draft.ArxivCategories ?? \"\";", page);
        Assert.Contains("State.ArxivCategoriesText = string.Join(\", \", old.ArxivCategories", page);
        // The check and the run both get the codes, and only while arXiv is ticked.
        Assert.Contains("ArxivCategories: ArxivCategoriesSent(), ExtractionFields: AuBtechReviewAgent.StudyExtractor.FieldLines(State.ExtractionFields), Frame: State.QuestionFrame());", page);
        Assert.Contains("ArxivCategories: draft.ArxivCategories, ExtractionFields: draft.ExtractionFields, Frame: draft.Frame);", page);
        Assert.Contains("State.ExtractionFields = draft.ExtractionFields ?? \"\";", page); // the draft keeps the extraction fields (#1028)
        Assert.Contains("if (!State.SelectedSources.Contains(\"arxiv\")) return null;", page);
        // A guard error opens the criteria and goes to the field.
        Assert.Contains("(AuBtechReviewAgent.Components.Dashboard.ArxivCategoriesField.ErrorPrefix, \"f-arxiv-categories\")", page);
        Assert.Contains("\"f-sources\", \"f-arxiv-categories\", \"f-directive\"", page);
        // The field is in Advanced options, which opens by itself on a category error and names the categories when open.
        int advanced = page.IndexOf("<span>Advanced options</span>", StringComparison.Ordinal);
        int field = page.IndexOf("<ArxivCategoriesField Available=", StringComparison.Ordinal);
        Assert.True(advanced >= 0 && field > advanced, "the field follows the Advanced options summary");
        Assert.Contains("open=\"@AdvancedForced()\"", page);
        Assert.Contains("on.Add(\"arXiv: \" + string.Join(\", \", arxiv));", page);
        // "What you asked" names them after the sources.
        int sources = page.IndexOf("@SettingRow(\"Sources\"", StringComparison.Ordinal);
        int categories = page.IndexOf("@SettingRow(\"arXiv categories\", arxivCodes)", StringComparison.Ordinal);
        Assert.True(sources >= 0 && categories > sources, "the categories follow the sources");
    }

    private static ReviewRequest Request(params string[] codes) =>
        new("agent loops", "Map agent loop safety", "Agent architecture", "", 5, SelectedSources: new[] { "arxiv" }, ArxivCategories: codes);

    private static async Task<string> RenderAsync(UiStateContainer state, bool available = true, InputCheck? check = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(state);
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        var parameters = new Dictionary<string, object?> { ["Available"] = available, ["InputCheck"] = check };
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<ArxivCategoriesField>(ParameterView.FromDictionary(parameters));
            return System.Net.WebUtility.HtmlDecode(output.ToHtmlString());
        });
    }
}
