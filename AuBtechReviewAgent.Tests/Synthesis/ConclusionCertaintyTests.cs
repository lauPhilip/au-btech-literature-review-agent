using System.Linq;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #987 (run 63e454a5): the conclusion ended "...; on a small evidence base rated low certainty, these mechanisms are
/// suggested." The certainty is now its own sentence, written in code from the rating, and the conclusion check sends back
/// a sentence that ends on a bare passive or names the certainty itself.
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
            sources, EvidenceCertaintyTests.OneStudyRule, CertaintyWords.Systematic);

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
    public void TheSentenceFollowsTheConclusionOnlyWhenAnAnswerIsRated()
    {
        var a = Rate(1, new[] { 1 }, new CertaintySource(1, true, false, false, null));
        var file = new CertaintyFile { Answers = new() { a } };
        Assert.Equal("Agent loops recover. The evidence for this answer is of moderate certainty, because it rests on a single study.",
            EvidenceCertainty.AfterConclusion("Agent loops recover. ", file));
        Assert.Equal("Agent loops recover.", EvidenceCertainty.AfterConclusion("Agent loops recover.", null));
        Assert.Equal("", EvidenceCertainty.ConclusionSentence(new[] { new CertaintyAssessment { Number = 1, NotRated = "No evidence." } }));
    }

    [Fact]
    public void TheConclusionCountsTheStudiesThatAreNotEmpirical()
    {
        // Run eba2ba51 (issue #1336): "some of its four studies are not empirical" for an answer with one such study.
        var a = Rate(2, new[] { 1, 2, 3, 4 }, new(1, false, true, false, null), new(2, true, true, false, null), new(3, true, true, false, null), new(4, true, true, false, null));
        Assert.Equal(new[] { 1 }, a.NotEmpirical);
        Assert.Equal("The evidence for this answer is of low certainty, because one of its four studies is not empirical and all four were read from the abstract only.",
            EvidenceCertainty.ConclusionSentence(new[] { a }));
    }

    [Fact]
    public void AStudyWithNoTextIsNotCalledNonEmpirical()
    {
        var none = Rate(1, new[] { 1, 2, 3 }, new(1, true, false, false, null, DesignRead: false), new(2, true, false, false, null, DesignRead: false),
            new(3, true, false, false, null, DesignRead: false));
        Assert.Equal("low", none.Start);
        Assert.Contains("because none of its three studies had a text its design could be read from", EvidenceCertainty.ConclusionSentence(new[] { none }));
        var one = Rate(1, new[] { 1 }, new CertaintySource(1, true, false, false, null, DesignRead: false));
        Assert.Contains("it rests on a single study, which had no text its design could be read from", EvidenceCertainty.ConclusionSentence(new[] { one }));
    }

    [Fact]
    public void AnOlderCertaintyFileWithoutTheListKeepsTheOldWording()
    {
        var old = new CertaintyAssessment { Number = 1, Sources = new() { 1, 2, 3 }, Start = "moderate", Overall = "moderate" };
        Assert.Equal("The evidence for this answer is of moderate certainty, because some of its three studies are not empirical.",
            EvidenceCertainty.ConclusionSentence(new[] { old }));
    }

    [Fact]
    public void AnswersThatShareALevelShareASentence()
    {
        // Run 8ae1e09d (issue #1439) printed "is of high certainty" three times in a row.
        CertaintySource Read(int n) => new(n, true, false, false, null);
        var moderate = Rate(1, new[] { 1, 2, 3 }, new(1, false, false, false, null), Read(2), Read(3));
        var high = new[] { 2, 3, 4 }.Select(q => Rate(q, new[] { 2, 3 }, Read(2), Read(3))).ToList();
        Assert.Equal("The evidence for the answer to the first question is of moderate certainty, because one of its three studies is not empirical. " +
                     "The evidence for the answers to the second, third and fourth questions is of high certainty.",
            EvidenceCertainty.ConclusionSentence(new[] { moderate }.Concat(high).ToList()));
    }

    [Fact]
    public void AnswersThatShareALevelButNotTheirReasonsNameTheirOwnReasonsAfterIt()
    {
        // Run dd375a23 (issue #1439): three very low answers, each reason repeating "of its 30 studies".
        CertaintySource Weak(int n, bool empirical, bool abstractOnly) => new(n, empirical, abstractOnly, true, null);
        var first = Rate(1, new[] { 1, 2, 3, 4 }, Weak(1, false, true), Weak(2, true, true), Weak(3, true, true), Weak(4, true, true));
        var second = Rate(2, new[] { 1, 2, 3 }, Weak(1, false, true), Weak(2, true, true), Weak(3, true, true));
        Assert.Equal(first.Overall, second.Overall);
        Assert.Equal($"The evidence for both answers is of {first.Overall} certainty. " +
                     "For the first, one of its four studies is not empirical and all four fail more than half of their MMAT criteria and were read from the abstract only. " +
                     "For the second, one of its three studies is not empirical and all three fail more than half of their MMAT criteria and were read from the abstract only.",
            EvidenceCertainty.ConclusionSentence(new[] { first, second }));
    }
}
