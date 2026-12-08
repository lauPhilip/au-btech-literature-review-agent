using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #987 (run 63e454a5): the conclusion ended "...; on a small evidence base rated low certainty, these mechanisms are
/// suggested." The certainty is now its own sentence, written in code from the rating, and the conclusion check sends back
/// a sentence that ends on a bare passive or names the certainty itself. Issue #1342: it counts the studies that are not
/// empirical where certainty.json records them, as the answer line does.
/// </summary>
public class ConclusionCertaintyTests
{
    private const string Run63e454a5 =
        "Software frameworks for agentic AI embed safety through layered separation of planning and execution and through runtime monitors; on a small evidence base rated low certainty, these mechanisms are suggested.";

    [Fact]
    public void Run63e454a5sClosingClauseIsSentBack()
    {
        string? problem = ReviewWriter.ConclusionWordingProblem(Run63e454a5, questions: true);
        Assert.NotNull(problem);
        Assert.Contains("ends on \"are suggested\", which says nothing", problem);
    }

    [Theory]
    [InlineData("Audit logs and supervisor checks are indicated.", "are indicated")]
    [InlineData("Layered designs is tentatively suggested.", "is tentatively suggested")]
    [InlineData("For oversight, a human sign-off was recommended.", "was recommended")]
    public void ASentenceEndingOnABarePassiveIsSentBack(string sentence, string ending) =>
        Assert.Contains($"ends on \"{ending}\"", ReviewWriter.ConclusionWordingProblem("Agent loops recover through supervisor checks. " + sentence, questions: false));

    [Theory]
    [InlineData("Further field trials are needed.")]
    [InlineData("Layered designs are suggested by two studies.")]
    [InlineData("The studies suggest that supervisor checks help agent loops recover.")]
    public void APassiveWithAnAgentOrAnAdjectiveIsKept(string sentence) =>
        Assert.Null(ReviewWriter.ConclusionWordingProblem(sentence, questions: true));

    [Fact]
    public void WithQuestionsTheConclusionLeavesTheCertaintyToCode()
    {
        const string named = "Agent loops recover through supervisor checks, on evidence of low certainty.";
        Assert.Contains("names the certainty (\"low certainty\")", ReviewWriter.ConclusionWordingProblem(named, questions: true));
        Assert.Null(ReviewWriter.ConclusionWordingProblem(named, questions: false));
        Assert.Contains("code adds the certainty of the answers after the conclusion, as its own sentence", ReviewWriter.ConclusionProseRule(true));
        Assert.Contains("never on a bare passive such as \"are suggested\"", ReviewWriter.ConclusionProseRule(true));
        Assert.Contains("Name how certain an answer is in words", ReviewWriter.ConclusionProseRule(false));
    }

    private static CertaintyAssessment Rate(int number, int[] cited, params CertaintySource[] sources) =>
        EvidenceCertainty.Assess(new CertaintyQuestion(number, $"RQ{number}", "How do agents stay safe?", "Agents stay safe [1].", cited, Array.Empty<CertaintyTheme>()),
            sources, CertaintyRule.Default, CertaintyWords.Systematic);

    [Fact]
    public void OneAnswerOnOneStudyNamesWhatLoweredIt()
    {
        var a = Rate(1, new[] { 1 }, new CertaintySource(1, Empirical: false, AbstractOnly: true, FailsAppraisal: false, null));
        Assert.Equal("very low", a.Overall);
        Assert.Equal("The evidence for this answer is of very low certainty, because it rests on a single study, which is not empirical and was read from the abstract only.",
            EvidenceCertainty.ConclusionSentence(new[] { a }));
    }

    [Fact]
    public void AnswersThatShareTheirRatingShareOneSentence()
    {
        var first = Rate(1, new[] { 1, 2 }, new(1, true, true, false, null), new(2, true, true, false, null));
        var second = Rate(2, new[] { 1, 2 }, new(1, true, true, false, null), new(2, true, true, false, null));
        Assert.Equal("The evidence for each answer is of moderate certainty, because both of its studies were read from the abstract only.",
            EvidenceCertainty.ConclusionSentence(new[] { first, second }));
    }

    [Fact]
    public void AnswersRatedDifferentlyGetASentenceEachAndHighCertaintyNeedsNoReason()
    {
        var high = Rate(1, new[] { 1, 2 }, new(1, true, false, false, null), new(2, true, false, false, null));
        var low = Rate(2, new[] { 3, 4, 5 }, new(3, false, false, false, null), new(4, false, false, false, null), new(5, true, false, false, null));
        Assert.Equal("The evidence for the answer to the first question is of high certainty. " +
                     "The evidence for the answer to the second question is of low certainty, because two of its three studies are not empirical.",
            EvidenceCertainty.ConclusionSentence(new[] { high, low }));
    }

    [Fact]
    public void TheShareOfStudiesThatAreNotEmpiricalIsCountedWhereItIsOnFile()
    {
        var sources = Enumerable.Range(1, 7).Select(r => new CertaintySource(r, Empirical: r > 2, false, false, null)).ToArray();
        var razaq = Rate(1, Enumerable.Range(1, 7).ToArray(), sources);
        Assert.Equal(new[] { 1, 2 }, razaq.NotEmpirical);
        Assert.Equal("The evidence for this answer is of moderate certainty, because two of its seven studies are not empirical.",
            EvidenceCertainty.ConclusionSentence(new[] { razaq }));

        var olderFile = new CertaintyAssessment { Number = 1, Sources = Enumerable.Range(1, 7).ToList(), Start = "moderate", Overall = "moderate" };
        Assert.Equal("The evidence for this answer is of moderate certainty, because some of its seven studies are not empirical.",
            EvidenceCertainty.ConclusionSentence(new[] { olderFile }));
    }

    [Fact]
    public void TheSentenceFollowsTheConclusionOnlyWhenAnAnswerIsRated()
    {
        var a = Rate(1, new[] { 1 }, new CertaintySource(1, true, false, false, null));
        var file = new CertaintyFile { Answers = new() { a } };
        Assert.Equal("Agent loops recover. The evidence for this answer is of moderate certainty, because it rests on a single study.",
            EvidenceCertainty.AfterConclusion("Agent loops recover. ", file));
        Assert.Equal("Agent loops recover.", EvidenceCertainty.AfterConclusion("Agent loops recover.", null));
        Assert.Equal("", EvidenceCertainty.ConclusionSentence(new[] { new CertaintyAssessment { Number = 1, NotRated = "No evidence." } }));
    }
}
