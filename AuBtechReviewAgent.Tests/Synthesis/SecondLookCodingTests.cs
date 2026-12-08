using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #1011: a study included at screening that the coding leaves out is coded once more with the research questions
/// in view, and a study left out again says so in its reason and in the synthesis overview.
/// </summary>
public class SecondLookCodingTests
{
    private static readonly string[] Questions = { "Which mechanisms keep agents safe?", "How are these mechanisms evaluated, and with what evidence?" };

    private static StudyExtraction Extraction(int reference) => new()
    {
        ReferenceNumber = reference, StudyType = "experiment", EvidenceBasis = "full text",
        KeyFindings = { new EvidencedValue { Value = "Agents resolved almost no tasks on the benchmark", Quote = "Agents resolved almost no tasks.", QuoteVerified = true } },
    };

    private static ReferencedPaper[] Papers() => new[] { new ReferencedPaper(1, "P1", "Energy of agent frameworks", "Agents resolved almost no tasks.", Array.Empty<DocumentChunk>()) };

    private const string LeftOut = """{"studies":[{"ref":1,"codes":[],"reason":"Studies energy use, not safety."}]}""";
    private const string Coded = """{"studies":[{"ref":1,"codes":[{"label":"benchmark of agent task resolution","findings":["F1.1"],"questions":["RQ2"]}]}]}""";

    private static Task<(List<ThematicCode> Codes, List<UncodedStudy> Uncoded)> Code(FakeChatService chat, IReadOnlyList<string>? questions) =>
        ThematicSynthesis.CodeStudiesAsync(chat, "Safe agents", Papers(), new[] { Extraction(1) }, 6, 1, questions: questions);

    [Fact]
    public async Task ALeftOutStudyIsCodedOnTheSecondLookAndMarked()
    {
        var chat = new FakeChatService().Returns(LeftOut).Returns(Coded);
        var (codes, uncoded) = await Code(chat, Questions);

        Assert.Empty(uncoded);
        var code = Assert.Single(codes);
        Assert.True(code.SecondLook);
        Assert.Equal("C1", code.Id);
        Assert.Equal(new[] { "RQ2" }, code.Questions);
        Assert.DoesNotContain("SECOND LOOK", chat.Prompts[0]);
        Assert.Contains("SECOND LOOK: an earlier coding left study 1 out", chat.Prompts[1]);
        Assert.Contains("RQ2: How are these mechanisms evaluated", chat.Prompts[1]);
    }

    [Fact]
    public async Task AStudyLeftOutAgainSaysItWasIncludedAtScreening()
    {
        var chat = new FakeChatService().Returns(LeftOut).Returns("""{"studies":[{"ref":1,"codes":[],"reason":"RQ2 comes closest, but it measures energy only."}]}""");
        var (codes, uncoded) = await Code(chat, Questions);

        Assert.Empty(codes);
        var study = Assert.Single(uncoded);
        Assert.True(study.SecondLook);
        Assert.Equal($"{ThematicSynthesis.SecondLookReason}: RQ2 comes closest, but it measures energy only.", study.Reason);
    }

    [Fact]
    public async Task WhenTheSecondCallFailsTheFirstReasonStands()
    {
        var chat = new FakeChatService().Returns(LeftOut).Throws(new HttpRequestException("down"));
        var (_, uncoded) = await Code(chat, Questions);

        var study = Assert.Single(uncoded);
        Assert.Equal("Studies energy use, not safety.", study.Reason);
        Assert.Null(study.SecondLook);
    }

    [Fact]
    public async Task WithoutQuestionsOrAfterAFailedCallThereIsNoSecondLook()
    {
        var without = new FakeChatService().Returns(LeftOut);
        var (_, uncoded) = await Code(without, null);
        Assert.Single(without.Prompts);
        Assert.Equal("Studies energy use, not safety.", Assert.Single(uncoded).Reason);

        var failed = new FakeChatService().Throws(new HttpRequestException("down"));
        var (_, failedOut) = await Code(failed, Questions);
        Assert.Single(failed.Prompts);
        Assert.StartsWith("The coding call failed", Assert.Single(failedOut).Reason);
    }

    [Fact]
    public async Task ASecondLookAnswerCountsAsACodingAnswer()
    {
        var reuse = new SynthesisReuse();
        var chat = new FakeChatService().Returns(LeftOut).Returns(Coded);
        await ThematicSynthesis.CodeStudiesAsync(chat, "Safe agents", Papers(), new[] { Extraction(1) }, 6, 1, questions: Questions, reuse: reuse);
        Assert.Equal(2, reuse.CodingAnswers);
        Assert.Equal(0, reuse.CodingAnswersReused);
    }

    [Theory]
    [InlineData("Studies energy use, not safety.", "studies energy use, not safety")]
    [InlineData("RQ2 comes closest, but it measures energy only.", "RQ2 comes closest, but it measures energy only")]
    [InlineData("LLMs are not studied.", "LLMs are not studied")]
    [InlineData("A", "A")]
    public void AReasonReadsInsideASentence(string reason, string inSentence) =>
        Assert.Equal(inSentence, new UncodedStudy(1, reason).ReasonInSentence());

    [Fact]
    public void TheOverviewSaysAStudyLeftOutAgainWasIncludedAtScreening()
    {
        var book = new ThematicCodebook
        {
            Codes = { new ThematicCode { Id = "C1", Reference = 1, Label = "guardrails" }, new ThematicCode { Id = "C2", Reference = 2, Label = "audits" } },
            Themes = { new Theme { Id = "T1", Name = "Controls", CodeIds = { "C1", "C2" }, Studies = { 1, 2 } } },
            Uncoded = { new UncodedStudy(3, $"{ThematicSynthesis.SecondLookReason}: energy only.") { SecondLook = true } },
        };
        Assert.Contains("The remaining study was not placed in a theme because a second coding found it to bear on no research question, though it was included at screening; the reasons",
            ThematicSynthesis.Overview(book, 3));

        book.Uncoded.Add(new UncodedStudy(4, "The coding call failed (HttpRequestException)."));
        Assert.Contains("The other 2 were not placed in a theme, 1 of them because a second coding found it", ThematicSynthesis.Overview(book, 4));
    }
}
