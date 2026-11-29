using AuBtechReviewAgent.Components.Dashboard;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #787: the New review form has a field for the arXiv categories of #774, under the database chips, shown
/// only while arXiv is ticked. It is kept in the draft and the pre-fill, sent with the run, and named on the run page.
/// </summary>
public class ArxivCategoriesFieldTests
{
    private static readonly IReadOnlyDictionary<string, bool> OpenSourcesOnly =
        SourceCatalog.All.ToDictionary(s => s.Key, s => s.KeyKind == SourceKeyKind.None);

    [Fact]
    public async Task TheFieldShowsUnderTheDatabasesWhileArxivIsTicked()
    {
        string html = await RenderAsync(new UiStateContainer { ArxivCategoriesText = "cs.SE, cs.AI" });

        int sources = html.IndexOf("id=\"f-sources\"", StringComparison.Ordinal);
        int field = html.IndexOf("id=\"f-arxiv-categories\"", StringComparison.Ordinal);
        int scopeEnd = html.IndexOf("</fieldset>", StringComparison.Ordinal);
        Assert.True(sources >= 0 && sources < field && field < scopeEnd, "the field is in the Scope group, after the databases");
        Assert.Contains("<label for=\"f-arxiv-categories\" class=\"ui-label\">arXiv categories <span class=\"font-normal text-muted\">(optional)</span></label>", html);
        Assert.Contains("value=\"cs.SE, cs.AI\"", html);
        Assert.Contains("placeholder=\"e.g. cs.SE, cs.AI\"", html);
        Assert.Contains("aria-describedby=\"h-arxiv-categories\"", html);
        Assert.Contains("arXiv is searched only in cs.SE or cs.AI. The other databases are not limited.", html);
        Assert.DoesNotContain("rounded", html[sources..scopeEnd]);
    }

    [Fact]
    public async Task WithoutArxivTheFieldIsGone()
    {
        var state = new UiStateContainer();
        state.SelectedSources.Remove("arxiv");

        Assert.DoesNotContain("f-arxiv-categories", await RenderAsync(state));
        Assert.DoesNotContain("f-arxiv-categories", await RenderAsync(new UiStateContainer(), SourceCatalog.All.ToDictionary(s => s.Key, s => s.Key != "arxiv")));
    }

    [Fact]
    public async Task AGuardErrorMarksTheField()
    {
        var check = ReviewInputGuard.Check(Request("cs.SE", "drop table"));
        Assert.False(check.IsValid);

        string html = await RenderAsync(new UiStateContainer { ArxivCategoriesText = "cs.SE, drop table" }, check: check);

        Assert.Contains("id=\"f-arxiv-categories\" type=\"text\" aria-describedby=\"h-arxiv-categories\" aria-invalid=\"true\"", html);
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
        Assert.Contains("string? ArxivCategories = null);", page);
        Assert.Contains("researchQuestionsText, State.ArxivCategoriesText);", page);
        Assert.Contains("State.ArxivCategoriesText = draft.ArxivCategories ?? \"\";", page);
        Assert.Contains("State.ArxivCategoriesText = string.Join(\", \", old.ArxivCategories", page);
        // The check and the run both get the codes, and only while arXiv is ticked.
        Assert.Contains("ArxivCategories: ArxivCategoriesSent());", page);
        Assert.Contains("ArxivCategories: draft.ArxivCategories);", page);
        Assert.Contains("if (!State.SelectedSources.Contains(\"arxiv\")) return null;", page);
        // A guard error opens the criteria and goes to the field.
        Assert.Contains("(AuBtechReviewAgent.Components.Dashboard.ArxivCategoriesField.ErrorPrefix, \"f-arxiv-categories\")", page);
        Assert.Contains("\"f-sources\", \"f-arxiv-categories\", \"f-directive\"", page);
        // "What you asked" names them after the sources.
        int sources = page.IndexOf("@SettingRow(\"Sources\"", StringComparison.Ordinal);
        int categories = page.IndexOf("@SettingRow(\"arXiv categories\", arxivCodes)", StringComparison.Ordinal);
        Assert.True(sources >= 0 && categories > sources, "the categories follow the sources");
    }

    private static ReviewRequest Request(params string[] codes) =>
        new("agent loops", "Map agent loop safety", "Agent architecture", "", 5, SelectedSources: new[] { "arxiv" }, ArxivCategories: codes);

    private static async Task<string> RenderAsync(UiStateContainer state, IReadOnlyDictionary<string, bool>? sources = null, InputCheck? check = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(state);
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        var parameters = new Dictionary<string, object?> { ["SourceAvailability"] = sources ?? OpenSourcesOnly, ["InputCheck"] = check };
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<CriteriaPanel>(ParameterView.FromDictionary(parameters));
            return System.Net.WebUtility.HtmlDecode(output.ToHtmlString());
        });
    }
}
