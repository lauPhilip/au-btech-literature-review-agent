using AuBtechReviewAgent.Components.Dashboard;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// New review while a run is going and when it is done (redesign step 7): RunProgressPanel and RunSummaryCard,
/// rendered to HTML with Blazor's HtmlRenderer as the server first sends them.
/// </summary>
public class RunViewTests
{
    private static readonly Guid Run = Guid.Parse("195564c6-31be-4be8-a09d-d7967c426c74");

    private static ReviewStats Running(string step, double fraction, string detail = "") => new()
    {
        ProgressPlan = RunProgress.Plan(true, false),
        ProgressStep = step,
        ProgressFraction = fraction,
        ProgressDetail = detail,
        ProcessingStage = RunStages.StageSynthesizing,
    };

    private static ReviewStats Finished() => new()
    {
        ProgressPlan = RunProgress.Plan(false, false),
        ProgressStep = RunProgress.Done,
        ProcessingStage = RunStages.StageComplete,
        TotalIdentified = 412,
        Included = 14,
        ThemesIdentified = 4,
        StudiesCitedInSynthesis = 12,
        CitationsChecked = 60,
        CitationsSupported = 45,
        CitationsPartiallySupported = 9,
        CitationsNotSupported = 3,
        CitationsInsufficientEvidence = 2,
        CitationsUnverifiable = 1,
    };

    [Fact]
    public async Task ARunningRunShowsItsStepTheObjectiveTheBarAndTheSevenSteps()
    {
        string html = await RenderAsync<RunProgressPanel>(new()
        {
            ["Stats"] = Running(RunProgress.Extraction, 0.5, "7 of 14 studies"),
            ["Stage"] = RunStages.StageSynthesizing,
            ["Objective"] = "Which safety mechanisms do agent frameworks use?",
            ["SourceCount"] = 4,
        });

        Assert.Contains("Review running · step 4 of 7", html);
        Assert.Contains("<h1 id=\"run-title\"", html);
        Assert.Contains("Which safety mechanisms do agent frameworks use?</h1>", html);
        Assert.Contains("role=\"progressbar\"", html);
        Assert.Contains($"aria-valuenow=\"{RunProgress.Percent(Running(RunProgress.Extraction, 0.5))}\"", html);
        foreach (var (title, _) in ReviewSteps.All) Assert.Contains(title, html);
        Assert.Equal(3, Count(html, "(done)"));
        Assert.Equal(1, Count(html, "(running)"));
        Assert.Equal(3, Count(html, "(waiting)"));
        Assert.Equal(1, Count(html, "aria-current=\"step\""));
        // The active step shows what it is doing; Search names how many sources the run asked.
        Assert.Contains("7 of 14 studies", html);
        Assert.Contains("4 sources", html);
        Assert.Contains("On record so far", html);
        Assert.Contains(">View the live log</button>", html);
        Assert.Contains("aria-expanded=\"false\"", html);
    }

    [Fact]
    public async Task OnAPhoneTheLiveLineStandsForTheActiveStepsLineAndTheSideCardsAreHidden()
    {
        string html = await RenderAsync<RunProgressPanel>(new()
        {
            ["Stats"] = Running(RunProgress.Search, 0.2),
            ["Stage"] = RunStages.StageScreening,
            ["Running"] = true,
        });

        // The live line under the title says what the active step does, so on a phone no step keeps its line.
        Assert.Equal(ReviewSteps.Count, Count(html, "text-muted max-sm:hidden\">"));
        Assert.Contains("class=\"ui-live mt-2 sm:mt-3\"", html);
        Assert.Contains("You can close this page. The review keeps running.", html);
        Assert.Contains("You can close this page</h2>", html);
        Assert.Equal(2, Count(html, "ui-card p-4 max-sm:hidden sm:p-5"));
        Assert.Contains("Your review</h1>", html);
        Assert.Equal("3 studies included from 9 records · 2 of 3 cited",
            RunSummaryCard.StudiesLine(new ReviewStats { Included = 1, TotalIdentified = 9, StudiesCitedInSynthesis = 2 }, studiesIncluded: 3));
    }

    [Fact]
    public async Task AStoppedRunMarksTheStepItStoppedAtAndShowsTheNotice()
    {
        RenderFragment notice = b => b.AddMarkupContent(0, "<p>The model did not answer.</p>");
        string html = await RenderAsync<RunProgressPanel>(new()
        {
            ["Stats"] = Running(RunProgress.Screening, 0.4),
            ["Stage"] = RunStages.StageFailed,
            ["Notice"] = notice,
        });

        Assert.Contains("Review stopped · step 3 of 7", html);
        Assert.Contains("(stopped here)", html);
        Assert.Contains("The model did not answer.", html);
        Assert.Contains(">stopped", html);
        Assert.DoesNotContain("You can close this page", html);
    }

    [Fact]
    public async Task AQueuedRunSaysItWaitsAndHasNoStepRunning()
    {
        string html = await RenderAsync<RunProgressPanel>(new()
        {
            ["Stats"] = new ReviewStats(),
            ["Stage"] = RunStages.StageQueued,
            ["QueuePosition"] = 2,
        });

        Assert.Contains("Review waiting · number 2 in line", html);
        Assert.Equal(ReviewSteps.Count, Count(html, "(waiting)"));
    }

    [Fact]
    public async Task ACancelledRunSaysSoAndMarksTheStepItStoppedAt()
    {
        string html = await RenderAsync<RunProgressPanel>(new()
        {
            ["Stats"] = Running(RunProgress.Screening, 0.4),
            ["Stage"] = RunStages.StageCancelled,
        });

        Assert.Contains("Review cancelled · step 3 of 7", html);
        Assert.Contains("The run was cancelled", html);
        Assert.Contains("(stopped here)", html);
        Assert.Contains(">stopped", html);
        Assert.DoesNotContain("You can close this page", html);
    }

    [Fact]
    public async Task TheCancelCardAsksOnceBeforeItActsAndStaysOnAPhone()
    {
        string first = await RenderAsync<CancelRunCard>(new());
        Assert.Contains(">Cancel review</button>", first);
        Assert.Contains("class=\"ui-btn-secondary", first);
        Assert.DoesNotContain("Yes, cancel", first);
        Assert.DoesNotContain("max-sm:hidden", first);

        string asking = await RenderAsync<CancelRunCard>(new() { ["Asking"] = true, ["Reason"] = "Wrong question" });
        Assert.Contains("Cancel this review?", asking);
        Assert.Contains("<label for=\"cancel-reason\"", asking);
        Assert.Contains("id=\"cancel-reason\" type=\"text\" maxlength=\"300\" value=\"Wrong question\"", asking);
        Assert.Contains(">Yes, cancel the review</button>", asking);
        Assert.Contains(">Keep it running</button>", asking);
        Assert.DoesNotContain(">Cancel review</button>", asking);

        string requested = await RenderAsync<CancelRunCard>(new() { ["Asking"] = true, ["Requested"] = true });
        Assert.Contains("role=\"status\">Cancelling.", requested);
        Assert.DoesNotContain("<button", requested);

        string problem = await RenderAsync<CancelRunCard>(new() { ["Problem"] = "It may have just finished." });
        Assert.Contains("role=\"alert\">It may have just finished.</p>", problem);
    }

    [Fact]
    public async Task AFinishedRunOpensWithTheOutcomeAndOnePrimaryAction()
    {
        string html = await RenderAsync<RunSummaryCard>(new()
        {
            ["Stats"] = Finished(),
            ["RunId"] = Run,
            ["Objective"] = "Which safety mechanisms do agent frameworks use?",
        });

        Assert.Contains("Review ready", html);
        Assert.Contains("Which safety mechanisms do agent frameworks use?</h1>", html);
        Assert.Contains("14 studies included from 412 records · 4 themes · 12 of 14 cited", html);
        Assert.Contains("60 citations checked against the papers", html);
        Assert.Contains("role=\"img\" aria-label=\"Of 60 citations: 45 supported, 9 partly supported, 3 not supported, 2 abstract only, 1 could not be verified.\"", html);
        Assert.Equal(1, Count(html, "ui-btn-primary"));
        Assert.Contains($"href=\"/spec-matrix/{Run}\" class=\"ui-btn-primary min-h-[52px] px-7 text-base max-sm:w-full\">Open the report</a>", html);
        Assert.Contains(">Review the 12 flagged citations</a>", html);
    }

    [Fact]
    public async Task OnAPhoneThePagesOwnCardFoldsInWithTheFiles()
    {
        RenderFragment side = b => b.AddMarkupContent(0, "<div class=\"ui-card\"><h2>This run</h2></div>");
        string html = await RenderAsync<RunSummaryCard>(new() { ["Stats"] = Finished(), ["RunId"] = Run, ["Side"] = side });

        // Issue #244: one folded line on a phone, holding the files and the page's card without its own frame.
        Assert.Contains($"This run and its {RunSummaryCard.FileCount} files</summary>", html);
        Assert.Contains("[&_.ui-card]:border-0", html);
        Assert.Equal(2, Count(html, "<h2>This run</h2>")); // once in the phone's fold, once beside the card from 640 px
        Assert.Contains("<div class=\"max-sm:hidden\"><div class=\"ui-card\"><h2>This run</h2>", html);
    }

    [Fact]
    public async Task AFinishedRunListsEverythingItProducedAndFoldsTheListOnAPhone()
    {
        string html = await RenderAsync<RunSummaryCard>(new() { ["Stats"] = Finished(), ["RunId"] = Run });

        Assert.Contains("Everything from this run", html);
        Assert.Contains($"All {RunSummaryCard.FileCount} files from this run</summary>", html);
        foreach (string href in new[] { "protocol.md", "references.bib", "references.ris", "screened.ris", "archive" })
            Assert.Equal(2, Count(html, $"href=\"/api/workspace/{Run}/{href}\""));
        Assert.Contains("Download<span class=\"sr-only\"> the archive</span>", html);
        Assert.Contains("Your review</h1>", html);
    }

    // The card says every citation is backed only when none is abstract only or unverifiable (#1284).
    [Theory]
    [InlineData(2, 1, "45 of 48 are backed by a passage in the paper they cite. The other 3 could not be confirmed from the text available and are marked, so you can judge them.")]
    [InlineData(1, 0, "45 of 46 are backed by a passage in the paper they cite. The other one could not be confirmed from the text available and is marked, so you can judge it.")]
    [InlineData(0, 0, "Every checked citation is backed by a passage in the paper it cites.")]
    public async Task AFinishedRunWithNothingFlaggedHasNoSecondButton(int abstractOnly, int unverifiable, string sentence)
    {
        var stats = Finished();
        stats.CitationsPartiallySupported = 0;
        stats.CitationsNotSupported = 0;
        stats.CitationsInsufficientEvidence = abstractOnly;
        stats.CitationsUnverifiable = unverifiable;
        string html = await RenderAsync<RunSummaryCard>(new() { ["Stats"] = stats, ["RunId"] = Run });

        Assert.DoesNotContain("flagged", html);
        Assert.Contains(sentence, html);
    }

    private static int Count(string text, string part)
    {
        int count = 0, at = 0;
        while ((at = text.IndexOf(part, at, StringComparison.Ordinal)) >= 0) { count++; at += part.Length; }
        return count;
    }

    [Fact]
    public async Task TheBlindSamplePanelShowsNoModelDecisionUntilThePersonHasSentTheirs()
    {
        var items = new[] { new BlindSampleItem("a", "Loops in agents", "An abstract."), new BlindSampleItem("b", "Soil", null) };
        string blind = await RenderAsync<BlindSamplePanel>(new() { ["Items"] = items, ["Inclusion"] = "Agent loops", ["Exclusion"] = "Agronomy" });

        Assert.DoesNotContain(typeof(BlindSamplePanel).GetProperties(), p => p.PropertyType == typeof(ScreeningLog) || p.PropertyType.ToString().Contains("ScreeningLog"));
        Assert.Contains("Loops in agents", blind);
        Assert.Contains("No abstract was found", blind);
        Assert.Contains("Agronomy", blind);
        Assert.DoesNotContain("Model", blind);
        Assert.DoesNotContain("model's decision", blind.Replace("the model's decisions until", ""));
        Assert.Contains("disabled", blind);

        var sample = new BlindSampleRecord { PaperIds = new() { "a", "b" }, Agreed = 1, Kappa = 0, Pabak = 0,
            Rows = new() { new("a", "Included", null, "Included"), new("b", "Included", null, "Excluded") } };
        string settle = await RenderAsync<BlindSamplePanel>(new() { ["Items"] = items, ["Sample"] = sample });
        Assert.Contains("agreed on 1 of 2", settle);
        Assert.Contains("Soil", settle);
        Assert.DoesNotContain("Loops in agents", settle);
        Assert.Contains("Yours stands", settle);
    }

    [Fact]
    public async Task TheReframePanelSaysWhatHappenedAndShowsEachPhraseWithItsMatches()
    {
        var file = new ReframeFile { Query = "domain and shared knowledge", Identified = 120, Included = 1, Threshold = 3,
            QueryMatches = new() { new("OpenAlex", 4200) },
            Suggestions = new() { new() { Query = "transactive memory", Kind = "field term", Why = "Management research uses this term.",
                Matches = new() { new("OpenAlex", 12345), new("Crossref", null, "not counted: 503") } } } };
        string html = await RenderAsync<ReframePanel>(new() { ["Reframe"] = file });

        Assert.Contains("Screening kept 1 study of the 120 records found. A review needs at least 3.", html);
        Assert.Contains("Your query \"domain and shared knowledge\" matched: OpenAlex 4,200", html);
        Assert.Contains("transactive memory", html);
        Assert.Contains("The field's own term", html);
        Assert.Contains("Matches: OpenAlex 12,345 · Crossref not counted", html);
        Assert.Contains("Go on with 1 study", html);
        Assert.DoesNotContain("rounded", html);

        string empty = await RenderAsync<ReframePanel>(new() { ["Reframe"] = new ReframeFile { Included = 0, Threshold = 3 } });
        Assert.Contains("No suggestions could be made this time", empty);
    }

    private static async Task<string> RenderAsync<TComponent>(Dictionary<string, object?> parameters) where TComponent : IComponent
    {
        var services = new ServiceCollection();
        services.AddLogging();
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<TComponent>(ParameterView.FromDictionary(parameters));
            // Text written from code is HTML-encoded ("·" as &#xB7;); decoded, the tests read as the page does.
            return System.Net.WebUtility.HtmlDecode(output.ToHtmlString());
        });
    }
}
