using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>The kinds of review on the start page: which can run, and how a run records its kind.</summary>
public class ReviewMethodTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "methods-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    [Fact]
    public void TheSystematicAndTheGreyLiteratureReviewAreAvailable()
    {
        Assert.Equal(new[] { "systematic", "multivocal", "rapid", "living", "grey" }, ReviewMethods.All.Select(m => m.Key));
        Assert.Equal(new[] { "systematic", "grey" }, ReviewMethods.All.Where(m => m.Available).Select(m => m.Key));
        Assert.False(ReviewMethods.Find("multivocal")!.Available); // stays off until the formal pool is built (block I)
        Assert.All(ReviewMethods.All, m =>
        {
            Assert.False(string.IsNullOrWhiteSpace(m.Standard));
            Assert.StartsWith("https://", m.StandardUrl);
            Assert.NotEmpty(m.Highlights);
        });
    }

    [Theory]
    [InlineData(null, "systematic")]
    [InlineData("SYSTEMATIC", "systematic")]
    [InlineData("living", "systematic")]   // coming soon: the form falls back to what can run
    [InlineData("narrative", "systematic")] // unknown
    [InlineData("grey", "systematic")]      // on, but run on its own pages, never by the systematic form
    public void TheFormAlwaysGetsAMethodThatCanRun(string? key, string expected) =>
        Assert.Equal(expected, ReviewMethods.AvailableOrDefault(key).Key);

    [Fact]
    public void AComingSoonMethodIsRefusedBeforeAnythingIsSpent()
    {
        var request = new ReviewRequest("agent loops", "", "Agent architecture", "", 3, Method: "multivocal");
        var check = ReviewInputGuard.Check(request);
        Assert.Contains(check.Errors, e => e.Contains("not available yet"));
        Assert.True(ReviewInputGuard.Check(request with { Method = "systematic" }).IsValid);
    }

    [Fact]
    public void ACardOfAnotherModuleIsNeverRunByTheSystematicEngine()
    {
        var request = new ReviewRequest("agent loops", "", "Agent architecture", "", 3, Method: "grey");
        var check = ReviewInputGuard.Check(request);
        Assert.Contains(check.Errors, e => e.Contains("started from its own page"));
        Assert.False(ReviewMethods.RunsHere(ReviewMethods.Find("grey")!));
        Assert.True(ReviewMethods.RunsHere(ReviewMethods.Default));
    }

    private static readonly ReviewModulesOptions RapidPreview = new() { Preview = { "rapid" } };

    private static ReviewRequest Rapid() => new("agent loops", "", "Agent architecture", "", RapidProfile.MaxRecordsPerSource,
        SelectedSources: new[] { "arxiv", "openalex" }, YearFrom: 2020, YearTo: 2026, Method: "rapid", YearReason: "Agent loops took off after 2020.",
        ResearchQuestions: new[] { "Which loops are used?", "How are they evaluated?" });

    [Fact]
    public void ARapidReviewRunsOnlyWhereItsCardIsInPreview()
    {
        Assert.True(ReviewInputGuard.Check(Rapid(), RapidPreview).IsValid);
        Assert.Contains(ReviewInputGuard.Check(Rapid()).Errors, e => e.Contains("not available yet")); // production: no preview
        Assert.True(ReviewInputGuard.Check(Rapid() with { Method = "systematic", MaxResultsPerSource = 200, CitationChaining = true }).IsValid);
    }

    public static TheoryData<string, Func<ReviewRequest, ReviewRequest>> RapidRules => new()
    {
        { "Research questions: a rapid review answers at most 2", r => r with { ResearchQuestions = new[] { "One?", "Two?", "Three?" } } },
        { "Databases: a rapid review searches at least 2", r => r with { SelectedSources = new[] { "arxiv" } } },
        { "Records per database: a rapid review takes at most 50", r => r with { MaxResultsPerSource = 51 } },
        { "Years: a rapid review needs a year range", r => r with { YearFrom = 0 } },
        { "Years: a rapid review needs a year range", r => r with { YearTo = 0 } },
        { "Why these years: a rapid review states in one line why", r => r with { YearReason = null } },
        { "Why these years: a rapid review states in one line why", r => r with { YearReason = "  " } },
        { "Why these years is 301 characters long; the limit is 300.", r => r with { YearReason = new string('a', 301) } },
        { "Who is this overview for is 201 characters long; the limit is 200.", r => r with { Audience = new string('a', 201) } },
        { "Citation chaining is off in a rapid review", r => r with { CitationChaining = true } },
    };

    [Theory]
    [MemberData(nameof(RapidRules))]
    public void ARapidReviewKeepsItsShortcutsFixed(string error, Func<ReviewRequest, ReviewRequest> change)
    {
        var check = ReviewInputGuard.Check(change(Rapid()), RapidPreview);
        Assert.Contains(check.Errors, e => e.StartsWith(error, StringComparison.Ordinal));
        Assert.Single(check.Errors);
    }

    private static readonly ReviewModulesOptions LivingPreview = new() { Preview = { LivingProfile.Key } };

    private static ReviewRequest Living() => new("agent loops", "", "Agent architecture", "", 20, SelectedSources: new[] { "arxiv" }, Method: LivingProfile.Key,
        Living: new LivingPlan("monthly", DateTime.UtcNow.AddYears(2).ToString("yyyy-MM-dd"), 4));

    [Fact]
    public void ALivingReviewRunsOnlyWhereItsCardIsInPreviewAndHasAPlan()
    {
        Assert.True(ReviewInputGuard.Check(Living(), LivingPreview).IsValid);
        Assert.Contains(ReviewInputGuard.Check(Living()).Errors, e => e.Contains("not available yet"));
        var defaults = ReviewInputGuard.Check(Living() with { Living = null }, LivingPreview);
        Assert.True(defaults.IsValid);
        Assert.Equal(new LivingPlan("quarterly", null, 3), LivingProfile.PlanOf(defaults.Request));
        Assert.Equal(new LivingPlan("yearly", null, 3), ReviewInputGuard.Check(Living() with { Living = new LivingPlan(" Yearly ", " ") }, LivingPreview).Request.Living);
    }

    public static TheoryData<string, Func<ReviewRequest, ReviewRequest>> LivingRules => new()
    {
        { "Update every: choose one of monthly, quarterly, six-monthly, yearly.", r => r with { Living = r.Living! with { Cadence = "weekly" } } },
        { "Quiet updates: give a number from 1 to 12.", r => r with { Living = r.Living! with { RetireAfterQuietUpdates = 0 } } },
        { "Quiet updates: give a number from 1 to 12.", r => r with { Living = r.Living! with { RetireAfterQuietUpdates = 13 } } },
        { "End date: write it as year-month-day", r => r with { Living = r.Living! with { EndDate = "next year" } } },
        { "End date: it must come after the first planned update", r => r with { Living = r.Living! with { EndDate = DateTime.UtcNow.AddDays(20).ToString("yyyy-MM-dd") } } },
        { "End date: at most 10 years ahead.", r => r with { Living = r.Living! with { EndDate = DateTime.UtcNow.AddYears(11).ToString("yyyy-MM-dd") } } },
    };

    [Theory]
    [MemberData(nameof(LivingRules))]
    public void ALivingReviewChecksItsPlan(string error, Func<ReviewRequest, ReviewRequest> change)
    {
        var check = ReviewInputGuard.Check(change(Living()), LivingPreview);
        Assert.Contains(check.Errors, e => e.StartsWith(error, StringComparison.Ordinal));
        Assert.Single(check.Errors);
    }

    [Fact]
    public void ALivingUpdateNearItsEndDateIsNotRefusedByTheRulesForANewReview()
    {
        string soon = DateTime.UtcNow.AddDays(20).ToString("yyyy-MM-dd");
        var parent = new ReviewState { Method = LivingProfile.Key, SearchQuery = "digital twins", InclusionCriteria = "Empirical studies.", Living = new LivingPlan("quarterly", soon, 3) };
        var update = LivingUpdate.RequestFor(parent);
        Assert.True(update.UpdatesEarlierVersion);
        Assert.True(ReviewInputGuard.Check(update, LivingPreview).IsValid);
        Assert.Contains(ReviewInputGuard.Check(update with { UpdatesEarlierVersion = false }, LivingPreview).Errors, e => e.StartsWith("End date: it must come after", StringComparison.Ordinal));
        Assert.Contains(ReviewInputGuard.Check(update with { Living = update.Living! with { EndDate = "soon" } }, LivingPreview).Errors, e => e.StartsWith("End date: write it", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("systematic")]
    [InlineData("living")]
    public async Task ARunRecordsItsMethodInTheLedgerAndProtocol(string method)
    {
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions())
        {
            WorkspaceRoot = _root,
            ChatFactory = _ => new FakeChatService().RespondsWith(PipelineTests.Respond),
            SourceFactory = _ => new PipelineTests.FakeSource(),
            Cache = ReviewCache.Disabled,
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
            Modules = LivingPreview,
        };
        var runId = Guid.NewGuid();
        await engine.RunReviewAsync(runId, new ReviewRequest("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 3,
            SelectedSources: new[] { "arxiv" }, DualScreening: false, Method: method, Living: method == "living" ? new LivingPlan("six-monthly", "2035-06-30", 2) : null));

        var state = engine.LoadState(runId)!;
        Assert.Equal(method, state.Method);
        string protocol = File.ReadAllText(Path.Join(_root, runId.ToString("N"), "protocol.md"));
        Assert.Contains($"Review type: {ReviewMethods.Find(method)!.Name}, reported following PRISMA 2020", protocol);
        if (method == "systematic")
        {
            Assert.Null(state.Living);
            Assert.DoesNotContain("Living review plan", protocol);
            return;
        }
        Assert.Equal(new LivingPlan("six-monthly", "2035-06-30", 2), state.Living);
        string due = DateTime.UtcNow.Date.AddMonths(6).ToString("yyyy-MM-dd");
        Assert.Contains($"- Living review plan (PRISMA-LSR item L1): searched again every 6 months, with the first update due by {due}. " +
            "A new version is made when an update includes a new study, an included study is found retracted or the method changes; " +
            "an update that finds none of these gives a short update note instead. The review retires on 2035-06-30, after 2 updates in a row " +
            "that include no new study, or when its owner retires it.", protocol);
    }
}
