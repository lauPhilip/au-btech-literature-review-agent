using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issues #945 and #946 (run 07eda61c): a theme said one gap twice for the same study, cited a study for the review's own
/// reading, and wrote a sentence that only said who reported what. The sentences are the ones the issues quote; the issue
/// elides words of the taxonomy sentence with "...", which are left out here.
/// </summary>
public class ThemeCallChecksTests
{
    internal const string TaxonomyGap = "A six-category vulnerability taxonomy identifies a design gap in combining local-first deployment with enterprise-grade security [4].";
    internal const string RemainingGap = "The remaining gap is that no framework pairs local-first deployment with enterprise-grade security, leaving fault-tolerance mechanisms without that combined design [4].";
    internal const string TogetherIndicate = "Together these indicate that safety is enforced both at the agent-architecture level and at the protocol level, though the evidence does not explain whether one layer suffices without the other [7].";
    internal const string ReportedBy = "Real-tool risk profiles are reported by [5], and test coverage improvements are reported by [3].";

    [Fact]
    public void ASentenceThatSaysTheGapOfTheSentenceBeforeItAgainForTheSameStudyIsSentBack()
    {
        string? problem = ReviewWriter.RepeatedNeighbourProblem(TaxonomyGap + " " + RemainingGap, "the subsection");
        Assert.NotNull(problem);
        Assert.Contains("no framework pairs local-first deployment", problem);
        Assert.Contains("says again what the sentence before it says", problem);
        // The model's likely next try drops "The remaining gap is that" and still repeats the gap.
        Assert.NotNull(ReviewWriter.RepeatedNeighbourProblem(TaxonomyGap + " No framework pairs local-first deployment with enterprise-grade security [4].", "the subsection"));
    }

    [Theory]
    // Neighbouring sentences on one study that add a mechanism, a figure or a contrast.
    [InlineData("One framework routes every tool call through a policy gateway [4]. The gateway logs each decision for a later audit [4].")]
    [InlineData("One study tests a multi-agent consensus protocol under Byzantine faults [2]. Under Byzantine faults, the multi-agent consensus protocol keeps 100% accuracy with up to 33% faulty nodes [2].")]
    [InlineData("A supervisor agent restarts failed workers within a fault-tolerant orchestration layer [3]. In fault-injection experiments, the supervisor agent cuts recovery time compared with a static pipeline [3].")]
    // The same words, but cited to different studies: a comparison, not a repeat.
    [InlineData("A design gap in combining local-first deployment with enterprise-grade security is reported for agent platforms [4]. A design gap in combining local-first deployment with enterprise-grade security also limits orchestration tools [6].")]
    // The same sentence in another paragraph is left to the check on repeated claims.
    [InlineData(TaxonomyGap + "\n\n" + "No framework pairs local-first deployment with enterprise-grade security [4].")]
    // An uncited reading after a cited finding is the form the own-reading rule asks for.
    [InlineData(TaxonomyGap + " The remaining gap is that no framework pairs local-first deployment with enterprise-grade security.")]
    public void OrdinaryNeighbouringSentencesPass(string text) =>
        Assert.Null(ReviewWriter.RepeatedNeighbourProblem(text, "the subsection"));

    [Fact]
    public void TheOwnReadingCheckOnTheThemeCallCatchesBothSentencesOfTheRun()
    {
        // The check has run on the theme call since #846, before v0.9.0; these pin that it covers the run's wording.
        Assert.Contains("Together these indicate", ReviewWriter.OwnReadingCitedProblem("Safety mechanisms appear in agentic frameworks [7]. " + TogetherIndicate, "the subsection"));
        Assert.Contains("The remaining gap is", ReviewWriter.OwnReadingCitedProblem(TaxonomyGap + " " + RemainingGap, "the subsection"));
    }

    [Theory]
    [InlineData(ReportedBy)]
    [InlineData("Latency costs are described in one study [2].")]
    [InlineData("Cost and quality are reported [3].")]
    public void ASentenceThatOnlySaysWhoReportedWhatIsSentBack(string sentence)
    {
        string? problem = ReviewWriter.EmptyReportedByProblem("Agents log their actions [1]. " + sentence, "the subsection");
        Assert.NotNull(problem);
        Assert.Contains(sentence, problem);
    }

    [Theory]
    [InlineData("Test coverage rises from 40 to 90 % in the cases reported by [3].")]
    [InlineData("[3] reports that generated tests raise coverage of driver code, while [5] finds unsafe tool calls in real settings.")]
    [InlineData("Unsafe tool calls are more common with real tools than in simulation, as reported by [5].")]
    [InlineData("Coverage gains reported by [3] depend on the size of the codebase.")]
    public void ASentenceThatSaysWhatWasFoundPasses(string sentence) =>
        Assert.Null(ReviewWriter.EmptyReportedByProblem(sentence, "the subsection"));
}
