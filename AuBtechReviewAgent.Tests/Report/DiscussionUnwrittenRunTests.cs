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
