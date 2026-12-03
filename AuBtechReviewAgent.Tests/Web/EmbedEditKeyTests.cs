using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The widget's edit key on the website (issue #925): the link to the run carries it after #, where no browser sends it to a
/// server, and the site's script moves it into storage and out of the address before the live connection starts.
/// </summary>
[Collection(ApiCollection.Name)]
public class EmbedEditKeyTests
{
    private const string Partner = "https://partner.example";
    private const string VisitorKey = "visitor-KEY-7d1e-embed-edit-key-test-do-not-store";

    private static string? Root()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Join(root, "AuBtechReviewAgent.sln"))) root = Path.GetDirectoryName(root);
        return root == null ? null : Path.Join(root, "AuBtechReviewAgent");
    }

    [Fact]
    public void The_widgets_links_carry_the_key_after_the_hash_and_never_in_the_query()
    {
        if (Root() is not { } app) return;
        string razor = File.ReadAllText(Path.Join(app, "Components", "Pages", "EmbedProgress.razor"));
        Assert.Contains("#edit-key={Uri.EscapeDataString(EditKey)}", razor);
        Assert.Equal(2, Regex.Matches(razor, "href=\"@ReviewLink\"").Count);
        Assert.DoesNotContain("href=\"/review/@RunId\"", razor);
        Assert.DoesNotContain("?edit", razor, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_site_takes_the_key_out_of_the_address_before_blazor_starts()
    {
        if (Root() is not { } app) return;
        string js = File.ReadAllText(Path.Join(app, "wwwroot", "js", "review-output.js"));
        Assert.Contains("#edit-key=([A-Za-z0-9_-]{20,128})$", js);
        Assert.Contains("saveEditKey(page[1].toLowerCase(), match[1])", js);
        Assert.Contains("history.replaceState(history.state, '', window.location.pathname + window.location.search)", js);

        // Both scripts load without defer, in order: the hash is gone before blazor.web.js opens the live connection.
        string shell = File.ReadAllText(Path.Join(app, "Components", "App.razor"));
        int ours = shell.IndexOf("js/review-output.js", StringComparison.Ordinal);
        int blazor = shell.IndexOf("_framework/blazor.web.js", StringComparison.Ordinal);
        Assert.True(ours > 0 && blazor > ours, "review-output.js must load before blazor.web.js");
        Assert.DoesNotMatch("review-output\\.js\"\\]\" (defer|async)", shell);
    }

    [Fact]
    public async Task The_key_of_a_widget_run_is_in_no_log_and_not_on_the_review_page()
    {
        using var host = new ApiTestHost(enabled: false);
        using var app = host.WithWebHostBuilder(b => b.UseSetting("Embed:AllowedOrigins:0", Partner));
        var start = await app.Services.GetRequiredService<EmbedStarter>()
            .StartAsync("agent loops", "Agent architecture", "", VisitorKey, false, "10.0.0.21", "http://localhost");
        var started = Assert.IsType<ReviewStarted>(start.Started);
        var until = DateTime.UtcNow.AddSeconds(90);
        while (DateTime.UtcNow < until && !PrismaReviewEngine.IsFinishedStage(
                   host.Engine.LiveStats(started.Id)?.ProcessingStage ?? host.Engine.LoadState(started.Id)?.Stats.ProcessingStage ?? ""))
            await Task.Delay(ApiTestHost.PollInterval);
        await host.WaitForRunAsync(started.Id, TimeSpan.FromSeconds(30));

        using var client = app.CreateClient();
        string page = await client.GetStringAsync("/review/" + started.Id);
        Assert.DoesNotContain(started.EditKey, page);
        Assert.DoesNotContain(started.EditKey, host.Logs.All);
        Assert.DoesNotContain(VisitorKey, host.Logs.All);
    }
}
