using System.Text.RegularExpressions;
using AuBtechReviewAgent.Components.Paper;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #969: the paper page offers its downloads in one place, the Download card (Components/Paper/DownloadCard.razor).
/// The card is rendered with Blazor's HtmlRenderer; the page is read as source, since it needs the review engine to render.
/// </summary>
public class PaperDownloadsTests
{
    private static readonly Guid Run = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static string Api => $"/api/workspace/{Run}";

    /// <summary>Every download of a systematic review's paper, by its address.</summary>
    private static string[] SystematicDownloads => new[]
    {
        $"{Api}/archive", $"{Api}/deposit", $"{Api}/references.bib", $"{Api}/references.ris", $"{Api}/screened.ris", $"{Api}/protocol.md",
    };

    [Fact]
    public async Task TheDownloadCardHasEveryDownloadAndPrintExactlyOnce()
    {
        string html = await RenderAsync<DownloadCard>(new() { ["RunId"] = Run, ["HasProtocol"] = true, ["OnPrint"] = Print() });

        foreach (string href in SystematicDownloads)
            Assert.Equal(1, Count(html, $"href=\"{href}\""));
        Assert.Equal(1, Count(html, "data-download-print"));
        Assert.Equal(1, Count(html, "<button"));
        // Print is hidden on phones, as the header button was.
        Assert.Matches("<li class=\"[^\"]*max-sm:hidden[^\"]*\" data-download-print", html);
        // Square card; only the buttons may be rounded.
        Assert.DoesNotMatch("<(section|ul|li)[^>]*class=\"[^\"]*rounded", html);
    }

    [Fact]
    public async Task TheCardLeavesOutPrintAndTheProtocolWhenThePageHasNeither()
    {
        string html = await RenderAsync<DownloadCard>(new() { ["RunId"] = Run, ["HasProtocol"] = false });

        Assert.DoesNotContain("data-download-print", html);
        Assert.DoesNotContain("<button", html);
        Assert.DoesNotContain("/protocol.md", html);
        Assert.Contains($"href=\"{Api}/archive\"", html);
    }

    [Fact]
    public async Task TheCitationPanelShowsTheCardOnceAndNoneInTheGallery()
    {
        var panel = new Dictionary<string, object?> { ["RunId"] = Run, ["HasProtocol"] = true, ["OnPrint"] = Print() };
        string run = await RenderAsync<CitationCheckPanel>(panel);
        string gallery = await RenderAsync<CitationCheckPanel>(new(panel) { ["ShowDownloads"] = false });
        string multivocal = await RenderAsync<CitationCheckPanel>(new() { ["RunId"] = Run, ["Multivocal"] = true });

        Assert.Equal(1, Count(run, ">Download</h2>"));
        Assert.Equal(1, Count(run, "data-download-print"));
        foreach (string href in SystematicDownloads)
            Assert.Equal(1, Count(run, $"href=\"{href}\""));

        Assert.DoesNotContain(">Download</h2>", gallery);
        Assert.DoesNotContain("/api/workspace/", gallery);

        // The grey literature paper keeps its own rows and, without a print action, no Print row.
        Assert.Contains($"href=\"{Api}/main.tex\"", multivocal);
        Assert.Contains($"href=\"/mlr-report/{Run}\"", multivocal);
        Assert.DoesNotContain("data-download-print", multivocal);
    }

    [Fact]
    public void TheHeaderBarHasNoDownloadsAndTheCardIsReachableAtEveryWidth()
    {
        string? page = PageSource.Read("SpecMatrix");
        if (page == null) return; // not run from the repository (packaged tests)
        string shell = ReportPageSource.Shell();
        string paper = File.ReadAllText(Path.Join(AppRoot(), "Modules", "Multivocal", "Pages", "MultivocalPaperPage.razor"));

        // The header bar: the shell's way back and each page's own actions (issue #1421).
        int start = shell.IndexOf("@BackLabel", StringComparison.Ordinal);
        int end = shell.IndexOf("@Actions", start, StringComparison.Ordinal);
        Assert.True(start > 0 && end > start, "the shell has its header bar");
        string actions = Between(page, "<Actions>", "</Actions>");
        foreach (string header in new[] { shell[start..end], actions, paper })
        {
            foreach (string file in new[] { "/archive", "/deposit", "/references.bib", "/references.ris", "/screened.ris", "/protocol.md", "/main.tex" })
                Assert.DoesNotContain(file, header);
        }
        Assert.DoesNotContain("PrintReport", actions);

        // The panel (1500 px and wider) and the narrow copy (below 1500 px) are each shown at the widths the other is hidden,
        // both give Print, and the gallery shows neither.
        var panel = Regex.Match(shell, @"<div class=""hidden min-\[1500px\]:block print:hidden"">\s*<CitationCheckPanel [^>]*/>");
        Assert.True(panel.Success, "the citation panel shows from 1500 px");
        Assert.Contains("ShowDownloads=\"ShowDownloads\"", panel.Value);
        Assert.Contains("OnPrint=\"OnPrint\"", panel.Value);

        var narrow = Regex.Match(shell, @"@if \(ShowDownloads\)\s*\{\s*<details class=""[^""]*min-\[1500px\]:hidden[^""]*""[^>]*>[\s\S]*?</details>");
        Assert.True(narrow.Success, "below 1500 px the card sits in the page's flow, outside the gallery");
        Assert.Equal(1, Count(narrow.Value, "<DownloadCard "));
        Assert.Contains("OnPrint=\"OnPrint\"", narrow.Value);
        Assert.Equal(1, Count(shell, "<DownloadCard "));
        Assert.Contains("ShowDownloads=\"!InGallery\" HasProtocol=\"hasProtocol\" OnPrint=\"PrintReport\"", page);
        Assert.Contains("HasProtocol=\"hasProtocol\" Multivocal=\"true\" OnPrint=\"PrintPaper\"", paper);
        Assert.Equal(0, Count(page, "<DownloadCard ") + Count(paper, "<DownloadCard "));
    }

    private static string AppRoot()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Join(root, "AuBtechReviewAgent.sln"))) root = Path.GetDirectoryName(root);
        return Path.Join(root!, "AuBtechReviewAgent");
    }

    private static string Between(string text, string from, string to)
    {
        int start = text.IndexOf(from, StringComparison.Ordinal);
        return text[start..text.IndexOf(to, start, StringComparison.Ordinal)];
    }

    private static EventCallback Print() => EventCallback.Factory.Create(new object(), () => { });

    private static int Count(string text, string part) => Regex.Matches(text, Regex.Escape(part)).Count;

    private static async Task<string> RenderAsync<T>(Dictionary<string, object?> parameters) where T : IComponent
    {
        var services = new ServiceCollection();
        services.AddLogging();
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters));
            return output.ToHtmlString();
        });
    }
}
