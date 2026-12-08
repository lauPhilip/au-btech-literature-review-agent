using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// A key finding of a systematic extraction is a result of the study (issue #1196): a verbless noun phrase or a quote
/// from the introduction or related work is sent back, and left out if the model keeps it. A result against the main
/// finding, or the condition under which results differ, is asked for as a "contrary" finding, kept beyond the cap and
/// shown in every theme block of its study (issue #1181). New file, since FindingCheck is a new type; the quotes are
/// the ones of the Tasarsu rerun 8a46657a and the Kozak rerun 460d00ba.
/// </summary>
public class FindingCheckTests
{
    private const string Intro = "IIoT faces serious and evolving security threats.";
    private const string Detector = "The detector reached 99.1% accuracy on the test set.";
    private const string Cheap = "Life cycle costs are 0.73 to 0.79 times those of diesel generators.";
    private const string Dear = "For the 28 kWh battery with 6 hours of use, life cycle costs are 1.01 to 1.14 times those of diesel.";

    private static ReferencedPaper Paper(string abstractText = "") => new(1, "p1", "Hybrid power for remote sites", abstractText, new[]
    {
        new DocumentChunk("p1", 1, $"1. Introduction {Intro} Many attacks go unseen. 2. Related Work Earlier detectors used rules."),
        new DocumentChunk("p1", 2, "Rule sets need manual upkeep and miss new attacks."),
        new DocumentChunk("p1", 3, $"3. Method We train a detector on network flows. 4. Results {Detector} {Cheap} {Dear}"),
    });

    private static string Finding(string value, string quote, string kind = "result") =>
        $$"""{"value":"{{value}}","quote":"{{quote}}","kind":"{{kind}}"}""";

    private static string Answer(params string[] findings) =>
        $$"""{"studyType":"experiment","method":{"value":"not reported","quote":""},"sample":{"value":"not reported","quote":""},"keyFindings":[{{string.Join(",", findings)}}],"limitations":{"value":"not reported","quote":""},"appraisalCategory":"not_empirical","appraisal":[]}""";

    [Theory]
    [InlineData("NP-hard combinatorial optimization problems", false)]
    [InlineData("Accuracy of 99.1% on the test set", false)]
    [InlineData("The detector reached 99.1% accuracy", true)]
    [InlineData("Life cycle costs were 0.73 to 0.79 times those of diesel", true)]
    [InlineData("The model reduces latency by 30%", true)]
    [InlineData("IIoT faces serious security threats", true)]
    public void AFindingNeedsAVerb(string value, bool hasVerb) => Assert.Equal(hasVerb, FindingCheck.HasVerb(value));

    [Fact]
    public void TheBackgroundRunsFromTheIntroductionToTheNextOtherHeading()
    {
        string background = FindingCheck.BackgroundText(Paper().Chunks);
        Assert.Contains(Intro, background);
        Assert.Contains("Rule sets need manual upkeep", background);
        Assert.DoesNotContain("We train a detector", background);
        Assert.DoesNotContain(Detector, background);
    }

    [Theory]
    [InlineData("IIoT faces serious security threats", Intro, "keyFindings[0] quotes the introduction or related work")]
    [InlineData("NP-hard combinatorial optimization problems", Detector, "keyFindings[0] (\"NP-hard combinatorial optimization problems\") has no verb")]
    public async Task AFindingFromTheIntroductionOrWithoutAVerbIsSentBack(string value, string quote, string problem)
    {
        var chat = new FakeChatService()
            .Returns(Answer(Finding(value, quote)))
            .Returns(Answer(Finding("The detector reached 99.1% accuracy", Detector)));
        var e = await StudyExtractor.ExtractAsync(chat, Paper(), focus: new ExtractionFocus());

        Assert.Contains("result of this study", chat.Prompts[0]);
        Assert.Contains(problem, chat.Prompts[1]);
        Assert.Equal(Detector, Assert.Single(e.KeyFindings).Quote);
        Assert.Null(e.Note);
    }

    [Fact]
    public async Task AnIntroductionQuoteTheAbstractRepeatsIsKept()
    {
        var chat = new FakeChatService().Returns(Answer(Finding("IIoT faces serious security threats", Intro)));
        var e = await StudyExtractor.ExtractAsync(chat, Paper(abstractText: Intro), focus: new ExtractionFocus());

        Assert.Single(chat.Prompts);
        Assert.Single(e.KeyFindings);
    }

    [Fact]
    public async Task ABackgroundFindingTheModelKeepsIsLeftOut()
    {
        var chat = new FakeChatService().RespondsWith(_ => Answer(Finding("IIoT faces serious security threats", Intro), Finding("The detector reached 99.1% accuracy", Detector)));
        var e = await StudyExtractor.ExtractAsync(chat, Paper(), focus: new ExtractionFocus());

        Assert.Equal(Detector, Assert.Single(e.KeyFindings).Quote);
        Assert.Contains("Left out 1 finding(s) that were not a result of the study.", e.Note);
    }

    [Fact]
    public async Task AContraryFindingIsKeptBeyondTheCapAndShownInEveryThemeOfItsStudy()
    {
        var chat = new FakeChatService().Returns(Answer(
            Finding("Life cycle costs were 0.73 to 0.79 times those of diesel", Cheap),
            Finding("The detector reached 99.1% accuracy", Detector),
            Finding("The detector reached high accuracy", Detector),
            Finding("Costs were 1.01 to 1.14 times diesel's with a 28 kWh battery used 6 hours", Dear, "contrary")));
        var e = await StudyExtractor.ExtractAsync(chat, Paper(), focus: new ExtractionFocus());

        Assert.Contains("\"kind\":\"contrary\"", chat.Prompts[0]);
        Assert.Equal(4, e.KeyFindings.Count);
        Assert.Equal(new[] { null, null, null, "contrary" }, e.KeyFindings.Select(f => f.Kind));

        var findings = ThematicSynthesis.VerifiedFindings(e).Select(f => new EvidenceFinding(f.Id, f.Finding.Value, f.Finding.Quote, FindingCheck.IsContrary(f.Finding))).ToList();
        var evidence = new ReviewEvidence { Sources = new[] { new EvidenceSource { Reference = 1, Findings = findings } } };
        var theme = new EvidenceTheme { Sources = new[] { 1 }, FindingIds = new Dictionary<int, IReadOnlyList<string>> { [1] = new[] { "F1.1" } } };
        string block = evidence.SourceBlock(1, theme, 0);

        Assert.Contains("Finding F1.1: Life cycle costs", block);
        Assert.Contains($"Finding F1.4{ReviewEvidence.ContraryLabel}: Costs were 1.01", block);
        Assert.DoesNotContain("F1.2", block);
    }

    [Fact]
    public async Task TheMultivocalAppraisalPromptAndChecksAreUnchanged()
    {
        var chat = new FakeChatService().Returns(Answer(Finding("NP-hard combinatorial optimization problems", Intro, "contrary")));
        var e = await StudyExtractor.ExtractAsync(chat, Paper());

        Assert.Single(chat.Prompts);
        Assert.DoesNotContain("\"kind\"", chat.Prompts[0]);
        Assert.Null(Assert.Single(e.KeyFindings).Kind);
    }
}
