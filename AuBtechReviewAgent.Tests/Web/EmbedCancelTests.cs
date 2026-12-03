using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Stopping the widget's review from the widget (issue #925): the cancel goes through the API's cancel with the edit key
/// the start returned, and the card promises no free review back, since the widget never uses one. The fake model waits
/// at a gate, so the review is caught while it runs.
/// </summary>
[Collection(ApiCollection.Name)]
public class EmbedCancelTests
{
    private const string Partner = "https://partner.example";
    private const string VisitorKey = "visitor-KEY-3b8c-embed-cancel-test-do-not-store";

    [Fact]
    public async Task The_widget_stops_its_running_review_with_the_edit_key_only()
    {
        using var gate = new ManualResetEventSlim(false);
        using var host = new ApiTestHost(enabled: false, gate: gate);
        using var app = host.WithWebHostBuilder(b => b.UseSetting("Embed:AllowedOrigins:0", Partner));
        var starter = app.Services.GetRequiredService<EmbedStarter>();
        try
        {
            var start = await starter.StartAsync("agent loops", "Agent architecture", "", VisitorKey, false, "10.0.0.31", "http://localhost");
            var started = Assert.IsType<ReviewStarted>(start.Started);
            Assert.True(host.ModelEntered.Wait(TimeSpan.FromSeconds(30)));

            Assert.False(starter.Cancel(started.Id, null, null, "http://localhost"));
            Assert.False(starter.Cancel(started.Id, "not-the-edit-key", null, "http://localhost"));
            Assert.False(starter.Cancel(Guid.NewGuid(), started.EditKey, null, "http://localhost"));
            Assert.True(host.Engine.IsRunActive(started.Id), "a refused stop leaves the run alone");

            Assert.True(starter.Cancel(started.Id, started.EditKey, "Wrong search words", "http://localhost"));
            gate.Set();
            await host.WaitForRunAsync(started.Id, TimeSpan.FromSeconds(30));

            var state = host.Engine.LoadState(started.Id)!;
            Assert.Equal(PrismaReviewEngine.StageCancelled, state.Stats.ProcessingStage);
            Assert.Equal("Wrong search words", state.CancelReason);
            Assert.False(starter.Cancel(started.Id, started.EditKey, null, "http://localhost"), "an ended review cannot be stopped again");
            Assert.DoesNotContain(started.EditKey, host.Logs.All);
            Assert.DoesNotContain(VisitorKey, host.Logs.All);
        }
        finally { gate.Set(); }
    }

    [Fact]
    public void The_widgets_card_shows_only_while_the_review_can_stop_and_promises_no_free_review()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Join(root, "AuBtechReviewAgent.sln"))) root = Path.GetDirectoryName(root);
        if (root == null) return;
        string pages = Path.Join(root, "AuBtechReviewAgent", "Components", "Pages");

        string widget = File.ReadAllText(Path.Join(pages, "EmbedReview.razor"));
        Assert.Contains("CancelRunCard", widget);
        Assert.Contains("FreeRun=\"false\"", widget);
        Assert.Contains("@if (CanStop)", widget);

        string code = File.ReadAllText(Path.Join(pages, "EmbedReview.Cancel.cs"));
        Assert.Contains("!PrismaReviewEngine.IsFinishedStage(stage)", code);
        Assert.Contains("Starter.Cancel(runId, editKey,", code);

        string card = File.ReadAllText(Path.Join(root, "AuBtechReviewAgent", "Components", "Dashboard", "CancelRunCard.razor"));
        Assert.Contains("@(FreeRun ? \" Your free review for today comes back, once a day.\" : \"\")", card);
        Assert.Contains("public bool FreeRun { get; set; } = true;", card);
    }
}
