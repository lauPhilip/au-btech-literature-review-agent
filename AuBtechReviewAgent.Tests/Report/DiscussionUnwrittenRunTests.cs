using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #723: in run 34d1af9a the discussion failed its checks, and the run threw away its three checked theme
/// subsections with it, so Results had only an overview and the paper no conclusion. A whole offline systematic review
/// whose discussion never passes now keeps its themes, says in the paper that the discussion is missing, and keeps a note.
/// A rapid run (decision 0021) writes no discussion and no closing parts on purpose: it says nothing is missing, keeps at
/// most three themes, and ends with the gaps written in code.
/// </summary>
public class DiscussionUnwrittenRunTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "nodiscussion-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private static string Respond(string prompt) =>
        prompt.Contains("You are writing the Discussion section") ? """{"text":""}""" : ReviewWriterTests.Respond(prompt);

    [Fact]
    public async Task AFailedDiscussionKeepsTheThemeSubsections()
    {
        var model = new FakeChatService().RespondsWith(Respond);
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions { MaxConcurrentRuns = 1 })
        {
            WorkspaceRoot = _root,
            ChatFactory = _ => model,
            SourceFactory = _ => new PipelineTests.FakeSource(),
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        };
        var runId = Guid.NewGuid();
        await engine.RunReviewAsync(runId, new ReviewRequest("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 3, SelectedSources: new[] { "arxiv" }));

        var state = engine.LoadState(runId)!;
        var report = System.Text.Json.JsonSerializer.Deserialize<PrismaReport>(File.ReadAllText(Path.Join(_root, runId.ToString("N"), "prisma-report.json")))!;
        List<string> prompts;
        lock (model.Prompts) prompts = model.Prompts.ToList();

        Assert.Null(state.ThematicSynthesis!.FallbackReason);
        Assert.NotEmpty(report.SynthesisSections);
        Assert.Equal(PrismaReviewEngine.DiscussionUnwrittenText, report.DiscussionItem);
        Assert.Contains(state.ThematicSynthesis.WritingNotes!, n => n.StartsWith("The discussion was not written"));
        Assert.DoesNotContain(prompts, p => p.Contains("[discussion] Discussion"));
    }

    [Fact]
    public async Task ARapidRunWritesNoDiscussionNorClosingAndEndsWithItsGaps()
    {
        var model = new FakeChatService().RespondsWith(ReviewWriterTests.Respond);
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions { MaxConcurrentRuns = 1 })
        {
            WorkspaceRoot = _root,
            ChatFactory = _ => model,
            SourceFactory = _ => new PipelineTests.FakeSource(),
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
            Modules = new ReviewModulesOptions { Preview = { RapidProfile.Key } },
        };
        var runId = Guid.NewGuid();
        await engine.RunReviewAsync(runId, new ReviewRequest("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 3,
            SelectedSources: new[] { "arxiv", "openalex" }, YearFrom: 2020, YearTo: 2026, Method: RapidProfile.Key, YearReason: "Agent loops took off after 2020."));

        var state = engine.LoadState(runId)!;
        var report = System.Text.Json.JsonSerializer.Deserialize<PrismaReport>(File.ReadAllText(Path.Join(_root, runId.ToString("N"), "prisma-report.json")))!;
        List<string> prompts;
        lock (model.Prompts) prompts = model.Prompts.ToList();
        using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(engine.GenerateWorkspaceArchiveFromDisk(runId)));
        using var reader = new StreamReader(archive.GetEntry("main.tex")!.Open());
        string tex = reader.ReadToEnd();

        Assert.Equal(RunStages.StageComplete, state.Stats.ProcessingStage);
        Assert.InRange(state.ThematicSynthesis!.Themes.Count, 1, RapidProfile.MaxThemes);
        Assert.Equal((3, 3), ThematicSynthesis.ThemeRange(30, RapidProfile.ThemeCap(new SynthesisOptions().MaxThemes)));
        Assert.DoesNotContain(prompts, p => p.Contains("You are writing the Discussion section") || p.Contains("You are writing the sections that follow the discussion"));
        Assert.Equal(("", ""), (report.DiscussionItem, report.ConclusionItem));
        Assert.DoesNotContain(state.ThematicSynthesis.WritingNotes ?? new(), n => n.Contains("not written"));
        Assert.Contains("AI-GENERATED RAPID REVIEW", tex);
        Assert.Contains(@"\section{Limitations}", tex);
        Assert.Contains(@"\section{Gaps in the evidence}", tex);
        Assert.Contains("may be a gap in this search rather than in the literature", tex);
        Assert.DoesNotContain(@"\section{Discussion}", tex);
        Assert.DoesNotContain(@"\section{Conclusion}", tex);
        Assert.Equal("Agent loops took off after 2020.", state.YearReason);
        string protocol = File.ReadAllText(Path.Join(_root, runId.ToString("N"), "protocol.md"));
        Assert.Contains("publication years 2020–2026 (the reviewer's reason: “Agent loops took off after 2020”); English only", protocol);
        Assert.Contains("no citation chaining and no most-cited seed studies", protocol);
        Assert.Contains("As a rapid review, the search was limited to records published from 2020 to 2026", tex);
        Assert.Contains("This is a rapid review, and its shortcuts bring biases of their own", tex);
    }

    [Theory]
    [InlineData(0, 0, "No record was removed for its language. ")]
    [InlineData(1, 0, "One record was removed before screening because its source names another language. ")]
    [InlineData(3, 1, "3 records were removed before screening because their sources name another language, and one record whose source names no language was kept. ")]
    [InlineData(0, 4, "No record was removed for its language, and 4 records whose source names no language were kept. ")]
    public void ARapidRunsMethodAndLimitationsNameItsSearchLimits(int otherLanguage, int unknown, string languageSentence)
    {
        var state = new ReviewState
        {
            Method = RapidProfile.Key, YearFrom = 2018, YearTo = 2025, YearReason = " Large language models arrived in 2018. ", MaxResultsPerSource = 50,
            SelectedSources = new() { "arxiv", "openalex", "crossref" }, UnavailableSources = new() { "crossref" },
            Stats = new ReviewStats { OtherLanguage = otherLanguage, LanguageUnknown = unknown },
        };

        Assert.Equal("As a rapid review, the search was limited to records published from 2018 to 2025 (the reviewer's reason: “Large language models arrived in 2018”), and to records in English. "
            + languageSentence + "Citation chaining and the most-cited seed studies were not used. ", RapidLimitsText.Method(state));
        string limits = RapidLimitsText.Limitations(state);
        Assert.StartsWith("This is a rapid review, and its shortcuts bring biases of their own: the year range (2018 to 2025) leaves out older and newer studies; ", limits);
        Assert.Contains("taking at most 50 records from each of two databases misses studies indexed only elsewhere or ranked lower; and without citation chaining", limits);
        Assert.Equal(unknown > 0, limits.Contains("although records with no language named were kept"));
        Assert.Contains(limits, MethodsSectionWriter.ReviewProcessLimitations(state, "m", "m"));

        state.Method = ReviewMethod.SystematicKey;
        Assert.Equal(("", ""), (RapidLimitsText.Method(state), RapidLimitsText.Limitations(state)));
        Assert.Equal("", RapidLimitsText.Protocol(new ReviewRequest("q", "o", "i", "e", 50, YearFrom: 2018, YearTo: 2025)));
        var rapid = new ReviewRequest("q", "o", "i", "e", 50, YearFrom: 2018, YearTo: 2025, Method: RapidProfile.Key);
        Assert.DoesNotContain("Who the overview is for", RapidLimitsText.Protocol(rapid));
        Assert.EndsWith("seed studies.\n- Who the overview is for (the reviewer's words): “Hospital IT managers”.", RapidLimitsText.Protocol(rapid with { Audience = " Hospital IT managers. " }));
    }

    [Fact]
    public void TheGapsNameThinThemesUnansweredQuestionsAndUnplacedStudies()
    {
        var book = new ThematicCodebook
        {
            Themes = { new Theme { Name = "Recovery", Studies = { 1, 2 } }, new Theme { Name = "Audit", Studies = { 3 } } },
            Unanswered = new() { new UnansweredQuestion("What does it cost?", "no study") },
            Uncoded = { new UncodedStudy(4, "no finding") },
        };

        Assert.Equal("The theme \u201cAudit\u201d rests on one study, so it is the thinnest part of this overview. No included study spoke to the research question \u201cWhat does it cost?\u201d. 1 of the 4 included studies fit no theme, so what it reports is not summarised here. A rapid review searches fewer sources and screens most records once, so a gap named here may be a gap in this search rather than in the literature.",
            RapidBriefText.Gaps(book, 4));
        Assert.StartsWith("The one theme rests on more than one study, and every included study fits it.", RapidBriefText.Gaps(new ThematicCodebook { Themes = { new Theme { Name = "R", Studies = { 1, 2 } } } }, 2));
        Assert.StartsWith("The included studies could not be grouped into themes", RapidBriefText.Gaps(null, 0));
    }
}
