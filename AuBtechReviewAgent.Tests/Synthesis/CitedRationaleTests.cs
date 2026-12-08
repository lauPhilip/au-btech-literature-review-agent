using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #248: two sentences of a live run's rationale had no citation and came from the model's general knowledge.
/// The prompt asks for cited sentences only, and code leaves out every uncited sentence of the rationale and records
/// it in the writing ledger, in the systematic review and in the grey literature review.
/// </summary>
public class CitedRationaleTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "rationale-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private const string General = "High-stakes applications make context failures risk serious harm.";
    private const string Urgent = "There is an urgent need for systematic reviews.";
    private const string Gap = "How long such summaries stay faithful over many turns is not yet known.";

    [Fact]
    public void OnlyTheCitedSentencesAndTheClosingGapAreKeptInTheirParagraphs()
    {
        string rationale = $"{General} Agents keep a running summary [1].\n\n{Urgent} Retrieval brings in only what is needed [2]. {Gap}";

        string kept = ReviewWriter.CitedSentencesOnly(rationale, out var log);

        Assert.Equal($"Agents keep a running summary [1].\n\nRetrieval brings in only what is needed [2]. {Gap}", kept);
        Assert.NotNull(log);
        Assert.Equal(ReviewWriter.RationaleCitedOnlyField, log!.FieldName);
        Assert.Equal((rationale, kept, true), (log.OriginalText, log.RefinedText, log.Applied));
        Assert.Equal($"Left out in code, because they carry no citation: \"{General}\" \"{Urgent}\" Kept as the statement of the gap, because it reports no finding: \"{Gap}\"", log.Note);
    }

    [Fact]
    public void AGapThatReportsAFindingIsLeftOutAndAKeptGapIsStillLogged()
    {
        const string cited = "Agents keep a running summary [1].";
        const string reported = "Studies report that summaries lose 30 percent of the detail.";
        Assert.Equal(cited, ReviewWriter.CitedSentencesOnly($"{cited} {reported}", out var log));
        Assert.Contains($"The closing sentence was not kept as the gap: \"{reported}\" has no citation", log!.Note);

        string withGap = $"{cited} {Gap}";
        Assert.Same(withGap, ReviewWriter.CitedSentencesOnly(withGap, out var kept));
        Assert.False(kept!.Applied);
        Assert.Contains("Kept as the statement of the gap", kept.Note);
    }

    [Fact]
    public void AnUncitedSentenceThatTheNextCitedSentencePointsBackToIsKeptWithIt()
    {
        // Issue #961 (run b0ead76c): the rationale opened "They solve this problem ... [1]." once the sentences before it were left out.
        const string lead = "Damaged robots must diagnose their own faults while they act.";
        const string pointing = "They solve this problem with Monte Carlo tree search [1].";
        string rationale = $"{General} {lead} {pointing} Agents keep a running summary [2].";

        string kept = ReviewWriter.CitedSentencesOnly(rationale, out var log);

        Assert.Equal($"{lead} {pointing} Agents keep a running summary [2].", kept);
        Assert.Null(ReviewWriter.RationaleOpeningProblem(kept));
        Assert.Contains($"Left out in code, because it carries no citation: \"{General}\"", log!.Note);
        Assert.Contains($"Kept without a citation, because the cited sentence after it points back to it: \"{lead}\"", log.Note);
        Assert.NotNull(ReviewWriter.RationaleOpeningProblem(pointing));
        Assert.NotNull(ReviewWriter.RationaleOpeningProblem("This problem is hard [1]."));
    }

    [Fact]
    public void ARationaleThatIsCitedThroughoutIsLeftAlone()
    {
        const string rationale = "Agents keep a running summary [1]. Retrieval brings in only what is needed [2].";
        Assert.Same(rationale, ReviewWriter.CitedSentencesOnly(rationale, out var log));
        Assert.Null(log);
    }

    [Fact]
    public async Task AFrontMatterWhoseRationaleHasNoCitationIsSentBack()
    {
        static string Front(string rationale) => System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
            { ["title"] = "Agent memory: a systematic review", ["abstract"] = "We read the studies.", ["rationale"] = rationale, ["objectives"] = "To map agent memory." });
        var model = new FakeChatService().Returns(Front(General)).Returns(Front("Agents keep a running summary [1]."));

        var front = await ReviewWriter.WriteFrontMatterAsync(model, WritingProfile.Systematic, "agent memory", "Map agent memory", "Studies: 2.",
            new[] { new SynthesisSection { Field = "synthesis-1", Heading = "Memory", Text = "Agents keep a running summary [1]." } }, "", "[1] A. [2] B.", 2);

        Assert.Equal("Agents keep a running summary [1].", front!.Rationale);
        Assert.Contains("YOUR PREVIOUS ANSWER WAS REJECTED: the rationale has no citation", model.Prompts[1]);
        Assert.Contains("leave out a sentence you cannot cite, since code removes every other rationale sentence without a citation", model.Prompts[0]);
    }

    [Fact]
    public async Task TheSystematicReviewLeavesOutTheUncitedSentencesAndRecordsThem()
    {
        var model = new FakeChatService().RespondsWith(p => p.Contains("You are writing the title, abstract, rationale and objectives")
            ? ReviewWriterTests.Respond(p).Replace("\"rationale\":\"", $"\"rationale\":\"{General} ")
            : ReviewWriterTests.Respond(p));
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions { MaxConcurrentRuns = 1 })
        {
            WorkspaceRoot = _root,
            ChatFactory = _ => model,
            SourceFactory = _ => new PipelineTests.FakeSource(),
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        };
        var runId = Guid.NewGuid();
        await engine.RunReviewAsync(runId, new ReviewRequest("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 3, SelectedSources: new[] { "arxiv" }));

        string folder = Path.Join(_root, runId.ToString("N"));
        var report = System.Text.Json.JsonSerializer.Deserialize<PrismaReport>(File.ReadAllText(Path.Join(folder, "prisma-report.json")))!;
        Assert.Equal("Agent loops act on tools and data without a person approving each step [1, 2].", report.RationaleItem);
        var ledger = System.Text.Json.JsonSerializer.Deserialize<List<StyleDeltaLog>>(File.ReadAllText(Path.Join(folder, "stylistic-transformation-ledger.json")))!;
        var dropped = Assert.Single(ledger, d => d.FieldName == ReviewWriter.RationaleCitedOnlyField);
        Assert.Contains(General, dropped.Note);
    }

    [Fact]
    public async Task TheGreyLiteratureReviewLeavesOutTheUncitedSentencesAndRecordsThem()
    {
        var input = MultivocalPaperTests.Input();
        var model = new FakeChatService().RespondsWith(p => p.Contains("You are writing the title, abstract, rationale and objectives")
            ? MultivocalWritingTests.Respond(p).Replace("\"rationale\":\"", $"\"rationale\":\"{Urgent} ")
            : MultivocalWritingTests.Respond(p));

        var (paper, _) = await MultivocalWriter.WritePaperAsync(model, input, _ => "We keep a running summary of the conversation.", "fake-model", parallelism: 1);

        Assert.Equal("One developer guide suggests that agents keep a running summary of the conversation [1].", paper.Rationale);
        var dropped = Assert.Single(paper.Style, d => d.FieldName == ReviewWriter.RationaleCitedOnlyField);
        Assert.Contains(Urgent, dropped.Note);
    }
}
