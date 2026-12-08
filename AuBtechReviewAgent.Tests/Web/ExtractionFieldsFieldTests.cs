using AuBtechReviewAgent.Components.Dashboard;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// Issue #1028: the reviewer's own extraction fields are typed in Advanced options, one per line, with the example in
// the placeholder, and a field the input check rejected is marked. The page source test checks that Advanced options
// opens for it and that the draft and the start carry the fields.
public class ExtractionFieldsFieldTests
{
    [Fact]
    public async Task TheFieldShowsItsTextTheExampleAndTheCheck()
    {
        string html = await RenderAsync(new UiStateContainer { ExtractionFields = "Setting [industrial, laboratory]" });

        Assert.Contains("<label for=\"f-fields\" class=\"ui-label\">Extraction fields <span class=\"font-normal text-muted\">(optional)</span></label>", html);
        Assert.Contains("placeholder=\"One per line, e.g. Setting: where the study was done [industrial, laboratory, other] (RQ1)\"", html);
        Assert.Contains(">Setting [industrial, laboratory]</textarea>", html);
        Assert.Contains("Each study's value comes with a quote from the paper, and Table A.2 shows it.", html);
        Assert.DoesNotContain("aria-invalid", html);

        var check = new InputCheck(null!, new[] { "Extraction fields: there are 7; the limit is 6." }, Array.Empty<InputFlag>());
        Assert.Contains("aria-invalid=\"true\"", await RenderAsync(new UiStateContainer(), check));
    }

    private static async Task<string> RenderAsync(UiStateContainer state, InputCheck? check = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(state);
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        var parameters = new Dictionary<string, object?> { ["InputCheck"] = check };
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<ExtractionFieldsField>(ParameterView.FromDictionary(parameters));
            return System.Net.WebUtility.HtmlDecode(output.ToHtmlString());
        });
    }
}
