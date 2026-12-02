using System.Text.Json;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #850 on a whole offline systematic review that included a review of other studies: the discussion prompt asks
/// for the earlier review to be set against the findings, and the self-check notes that the discussion cites none.
/// </summary>
public class EarlierReviewsRunTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "earlier-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private static string Respond(string prompt) => prompt.Contains("You are writing the Discussion section") ? """{"text":"Recovery and audits complement each other [1, 2]."}"""
        // Three studies are included here, one of them the review, so the codebook and the second coder cover all three.
        : prompt.Contains("You are building the codebook") ? """{"themes":[{"name":"Recovery and oversight","description":"How agent loops recover and are overseen.","codes":["C1","C2","C3"]}],"unassigned":[]}"""
        : prompt.Contains("second, independent coder") ? """{"studies":[{"ref":1,"themes":["T1"]},{"ref":2,"themes":["T1"]},{"ref":3,"themes":["T1"]}]}"""
        : ReviewWriterTests.Respond(prompt);

    [Fact]
    public async Task TheRunSendsTheEarlierReviewRuleAndTheSelfCheckNotesTheMissingCitation()
    {
        var model = new FakeChatService().RespondsWith(Respond);
        var review = new AcademicPaper("SCHOLAR_d", "Agent loops in practice: a systematic review of supervised recovery", "A systematic review of agent loops and their supervisors.", "Published: 2025", new() { "Ann Review" }, "Computing Surveys", "10.1145/1234567");
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions { MaxConcurrentRuns = 1 })
        {
            WorkspaceRoot = _root,
            ChatFactory = _ => model,
            SourceFactory = _ => new PipelineTests.FakeSource(review),
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        };
        var runId = Guid.NewGuid();
        await engine.RunReviewAsync(runId, new ReviewRequest("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 4, SelectedSources: new[] { "arxiv" }));

        var state = engine.LoadState(runId)!;
        Assert.Single(SecondaryStudy.In(state.Extractions));
        int reviewNumber = SecondaryStudy.In(state.Extractions).Keys.Single();

        string discussion = Assert.Single(model.Prompts, p => p.Contains("You are writing the Discussion section"));
        Assert.Contains($"earlier reviews: [{reviewNumber}] (systematic review). Say in one or two sentences how this review's findings agree or disagree with them", discussion);
        Assert.Contains(ReviewWriter.CitationLoadRule(WritingProfile.Systematic), discussion); // the rule on references per sentence stays in the prompt

        var file = JsonSerializer.Deserialize<PaperSelfCheckFile>(File.ReadAllText(Path.Join(_root, runId.ToString("N"), PaperSelfCheckFile.FileName)))!;
        var check = file.Checks.Single(c => c.Id == "earlier-reviews");
        Assert.Equal(13, check.Number);
        Assert.Equal(CheckOutcome.Note, check.Outcome);
        Assert.Contains($"[{reviewNumber}]", check.Summary);
    }
}
