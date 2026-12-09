using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #988: a finding from a review of other studies is reported as what the review found.</summary>
public class SecondaryFindingsTests
{
    private static readonly Dictionary<int, string> Reviews = new() { [3] = "systematic review" };

    // Run 63e454a5: Devgan's pooled figure stood as a finding of its own.
    private const string AsOwn = "HIL-integrated agentic test pipelines exhibit 15–25 percentage point better fault coverage [3].";
    private const string AsReview = "A systematic review of 25 studies reports 15–25 percentage point better fault coverage for HIL-integrated pipelines [3].";

    [Fact]
    public void ASentenceCitingOnlyAReviewWithoutSayingSoIsAProblem()
    {
        string problem = ReviewWriter.SecondaryFindingProblem(AsOwn, Reviews, "the subsection")!;
        Assert.StartsWith("the subsection: \"HIL-integrated", problem);
        Assert.Contains("cites only a systematic review [3], a review of other studies", problem);
        Assert.Contains("a systematic review of earlier studies reports X [3]", problem);
        // The phrasing the message suggests passes the check itself.
        Assert.True(ReviewWriter.SaysItIsAReview("A systematic review of earlier studies reports X [3]."));
    }

    [Theory]
    [InlineData(AsReview)]
    [InlineData("Across the 25 studies it covers, test pipelines gained coverage [3].")]
    [InlineData("A meta-analysis pooled a gain in coverage [3].")]
    [InlineData("Earlier reviews report a gain in coverage [3].")]
    [InlineData("Test pipelines gained coverage in the primary studies it read [3].")]
    public void ASentenceThatNamesTheReviewPasses(string sentence) =>
        Assert.Null(ReviewWriter.SecondaryFindingProblem(sentence, Reviews, "the subsection"));

    [Theory]
    [InlineData("An earlier systematic review [3] reports persistent challenges in interpretability, and [7] reports gaps in explainability.", "[7]")]
    [InlineData("Alerts overwhelm analysts [7]; a systematic review [3] reports the same.", "[7]")]
    [InlineData("A systematic review [3] reports X, and another review [7] reports Y.", null)]
    [InlineData("A systematic review [3] reports X, and it finds Y [3].", null)]
    [InlineData("A systematic review reports persistent challenges, while gaps remain in explainability [3].", null)]
    public void EachClauseOfASentenceNamesItsReview(string sentence, string? unnamed)
    {
        // El-Attar run 3363621a (#1361): the answer to RQ3 named the first review and reported the second as its own.
        var reviews = new Dictionary<int, string> { [3] = "systematic review", [7] = "systematic literature review" };
        string? problem = ReviewWriter.SecondaryFindingProblem(sentence, reviews, "an answer");
        if (unnamed == null) Assert.Null(problem);
        else Assert.Contains($"cites only a systematic literature review {unnamed}", problem);
    }

    [Fact]
    public void ASentenceThatAlsoCitesAPrimaryStudyOrNoReviewIsNotJudged()
    {
        Assert.Null(ReviewWriter.SecondaryFindingProblem("Test pipelines gain coverage [1, 3].", Reviews, "the subsection"));
        Assert.Null(ReviewWriter.SecondaryFindingProblem("Test pipelines gain coverage [1].", Reviews, "the subsection"));
        Assert.Null(ReviewWriter.SecondaryFindingProblem(AsOwn, new Dictionary<int, string>(), "the subsection"));
        // A review word inside a quote is the source's, not the sentence's.
        Assert.NotNull(ReviewWriter.SecondaryFindingProblem("Pipelines gain \"reviewed\" coverage [3].", Reviews, "the subsection"));
    }

    [Fact]
    public void TheRuleNamesOnlyTheThemesReviewsAndIsEmptyWithoutThem()
    {
        var evidence = Evidence();
        string rule = ReviewWriter.SecondaryFindingRule(evidence, new[] { 1, 2, 3 });
        Assert.StartsWith("[3] (systematic review) is a review of other studies: report its findings as what the review found", rule);
        Assert.Contains("Code sends back once", rule);
        Assert.Equal("", ReviewWriter.SecondaryFindingRule(evidence, new[] { 1, 2 }));
        Assert.Equal("", ReviewWriter.SecondaryFindingRule(new ReviewEvidence(), new[] { 3 }));
    }

    private static ReviewEvidence Evidence() => new()
    {
        Sources = Enumerable.Range(1, 3).Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2025)." }).ToList(),
        Themes = new[] { new EvidenceTheme { Id = "T1", Name = "Testing", Sources = new[] { 1, 2, 3 } } },
        SecondaryStudies = Reviews,
    };

    private const string Fixed = "Test pipelines gain coverage in practice [1, 2]. " + AsReview;

    [Fact]
    public async Task AThemeThatReportsAReviewAsItsOwnIsSentBackOnce()
    {
        var evidence = Evidence();
        var model = new FakeChatService()
            .Returns($$"""{"heading":"Testing","text":"Test pipelines gain coverage in practice [1, 2]. {{AsOwn}}"}""")
            .Returns($$"""{"heading":"Testing","text":"{{Fixed}}"}""");

        var (section, coverage) = await ReviewWriter.WriteThemeAsync(model, WritingProfile.Systematic, "Map testing", evidence, evidence.Themes[0], 1, referenceCount: 3);

        Assert.Equal(2, model.Prompts.Count);
        Assert.Contains("[3] (systematic review) is a review of other studies", model.Prompts[0]);
        Assert.Contains("cites only a systematic review [3]", model.Prompts[1]);
        Assert.Equal(Fixed, section!.Text);
        Assert.DoesNotContain(coverage.WritingNotes ?? new(), n => n.Contains("kept although"));
    }

    [Fact]
    public async Task AThemeThatStillDoesIsKeptWithANoteOnFile()
    {
        var evidence = Evidence();
        string text = $"Test pipelines gain coverage in practice [1, 2]. {AsOwn}";
        var model = new FakeChatService().Returns($$"""{"heading":"Testing","text":"{{text}}"}""").Returns($$"""{"heading":"Testing","text":"{{text}}"}""");

        var (section, coverage) = await ReviewWriter.WriteThemeAsync(model, WritingProfile.Systematic, "Map testing", evidence, evidence.Themes[0], 1, referenceCount: 3);

        Assert.Equal(2, model.Prompts.Count);
        Assert.Equal(text, section!.Text);
        Assert.Contains(coverage.WritingNotes!, n => n.StartsWith("The subsection was kept although a sentence still reports a review's finding as its own"));
    }
}
