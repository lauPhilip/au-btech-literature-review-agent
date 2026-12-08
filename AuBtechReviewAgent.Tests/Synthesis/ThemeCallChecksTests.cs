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

    // Issue #1150: a sentence said earlier in the same text, not only just before. Razaq 28a57554 cited he2025 for the
    // same claim at lines 407 and 415; El-Attar 983144f1 printed lines 595 and 603 word for word. Issue #1342, Razaq
    // eba2ba51: a sentence summed up the theme's first sentence for two of its sources.
    [Theory]
    [InlineData("LLM agents raise diagnosis accuracy for bearing faults [3]. Graph models link symptoms to causes [5]. Accuracy of bearing fault diagnosis rises with LLM agents [3].", true)]
    [InlineData("The evidence does not explain why some growers accept a premium while others face blocked adoption.\n\nCosts differ by farm size [2].\n\nThe evidence does not explain why some growers accept a premium while others face blocked adoption.", true)]
    [InlineData("LLM agents raise diagnosis accuracy for bearing faults [3]. Graph models link symptoms to causes [5]. LLM agents raise diagnosis accuracy for bearing faults to 92% [3].", false)]
    [InlineData("A design gap in combining local-first deployment with enterprise-grade security is reported for agent platforms [4]. Audits help [2]. A design gap in combining local-first deployment with enterprise-grade security also limits orchestration tools [6].", false)]
    [InlineData("One framework routes every tool call through a policy gateway [4]. Audits help [2]. The gateway logs each decision for a later audit [4].", false)]
    [InlineData("Approaches face recurring challenges: hallucination in specialized fields [1], scarce annotated corpora for nested entity extraction [2], and limited search paths in complex reasoning tasks [3]. A further challenge is multi-source data [4]. The studies point to scarce corpora [2] and limited search paths [3] as obstacles.", true)]
    [InlineData("Approaches face recurring challenges: hallucination in specialized fields [1], scarce annotated corpora for nested entity extraction [2], and limited search paths in complex reasoning tasks [3]. As a mitigation, data augmentation improves nested entity extraction when annotated corpora are scarce [2].", false)]
    public void ASentenceSaidEarlierInTheSameTextIsSentBack(string text, bool sentBack)
    {
        string? problem = ReviewWriter.SaidEarlierProblem(text, "the subsection");
        Assert.Equal(sentBack, problem != null);
        if (sentBack) Assert.Contains("says again what an earlier sentence says", problem);
    }

    // Issue #1174, El-Attar rerun 983144f1: line 417 left a question open and line 586 settled it; line 466 read agreement into the studies.
    [Fact]
    public void TheDiscussionMayNotSettleWhatTheResultsLeaveOpen()
    {
        const string results = "The divergence in detection rates is large [3, 5]. The evidence does not explain whether this reflects different evaluation criteria.";
        Assert.Contains("states as settled what the results leave open",
            ReviewWriter.SettledOpenQuestionProblem("The divergence is not explained by the different evaluation criteria used.", new[] { results }));
        Assert.Null(ReviewWriter.SettledOpenQuestionProblem("The divergence may reflect different evaluation criteria.", new[] { results }));
        Assert.Null(ReviewWriter.SettledOpenQuestionProblem("Alert volume is driven by sensor count [2].", new[] { results }));
        Assert.Null(ReviewWriter.SettledOpenQuestionProblem("The divergence is not explained by the different evaluation criteria used.", new[] { "The divergence in detection rates is large [3, 5]." }));
    }

    [Theory]
    [InlineData("These studies agree that combining model types addresses limitations of single-model approaches.", true)]
    [InlineData("False positive reduction emerges as a consistent benefit [1].", true)]
    [InlineData("About 55% of high-severity alerts would be judged false positives [1].", false)]
    public void AThemeMayNotReadAgreementIntoItsStudies(string sentence, bool sentBack) =>
        Assert.Equal(sentBack, ReviewWriter.ThemeAgreementProblem("Triage models rank alerts [2]. " + sentence) != null);

    [Fact]
    public void ADiscussionSentenceCopiedFromTheResultsIsSentBack()
    {
        const string result = "Rule-based diagnosis misses rare faults that only appear under heavy load [2].";
        Assert.Contains("copies a sentence of the results", ReviewWriter.CopiedResultsProblem("Diagnosis needs data. " + result, new[] { "Audits help [1]. " + result }));
        Assert.Null(ReviewWriter.CopiedResultsProblem("Together, rule-based diagnosis and missed faults point to a need for data [2].", new[] { result }));
        Assert.Null(ReviewWriter.CopiedResultsProblem("Rule-based diagnosis misses rare faults that only appear under heavy load in 40% of plants [2].", new[] { result }));
    }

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
    [InlineData("Diagnostic accuracy in manufacturing settings is reported [2, 9, 21].")]
    [InlineData("Autonomous chemical research [4] and fine-tuned LLM molecule generation [6] are reported.")]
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
    private static readonly List<(string Name, IReadOnlyCollection<int> Sources)> OtherThemes = new()
    {
        ("Limitations of Existing Diagnostic Approaches", new[] { 4, 7 }),
        ("AI Integration in Clinical Workflows", new[] { 9 }),
    };

    // Issues #1149 and #1190: the pointer sentences of the Razaq, Tasarsu and El-Attar runs of 7 December 2026, and the forms
    // that stay allowed. True means the subsection is sent back.
    [Theory]
    [InlineData("The accuracy metrics are reported under limitations of existing diagnostic approaches [2].", true)]
    [InlineData("Its scheduling layer is reported under AI integration [9].", true)]
    [InlineData("Task scheduling and reward design are reported in the theme on problem domains and application areas [5].", true)]
    [InlineData("The diagnostic error rates are reported under limitations of existing diagnostic approaches.", true)]
    [InlineData("The scheduling layer of the clinical agent is reported under AI integration [9].", false)]
    [InlineData("The false-alarm rate of rule-based diagnosis is reported under limitations of existing diagnostic approaches [2, 7].", false)]
    [InlineData("Diagnostic accuracy was reported under laboratory conditions only [2].", false)]
    [InlineData("The 87.7% accuracy of the diagnosis agent is detailed under limitations of existing diagnostic approaches [2].", true)]
    public void APointerMustNameAThemeThatReportsItsFinding(string sentence, bool sentBack)
    {
        string? problem = ReviewWriter.PointerProblem("Rule-based diagnosis misses rare faults [2]. " + sentence, "the subsection", OtherThemes);
        Assert.Equal(sentBack, problem != null);
        if (sentBack) Assert.Contains(sentence, problem);
    }

    internal const string HighRates = "The evaluation evidence contrasts high consensus accuracy in controlled settings [2] with high unsafe behavior rates in real-tool settings [5].";

    /// <summary>
    /// The evidence of the run's theme as the issue gives it: [2] reaches 100 % with up to 33 % Byzantine nodes and [3]
    /// raises coverage by 40 to 90 %. The run's extraction of [5] is not on file here; <paramref name="figureFor5"/> gives it
    /// a figure (made up for the test) to show what the check does when the extraction has one.
    /// </summary>
    internal static ReviewEvidence RunEvidence(bool figureFor5) => new()
    {
        Sources = new[]
        {
            Source(2, "100% consensus accuracy with up to 33% Byzantine nodes", "The protocol reached 100% consensus accuracy with up to 33% Byzantine nodes."),
            Source(3, "40 to 90 % coverage", "Generated tests raised coverage by 40 to 90 % across the projects."),
            Source(4, "a design gap in local-first deployment with enterprise-grade security", "No framework combines local-first deployment with enterprise-grade security."),
            figureFor5 ? Source(5, "unsafe behavior in 38% of real-tool episodes", "Agents behaved unsafely in 38% of the real-tool episodes.")
                       : Source(5, "unsafe behavior in real-tool settings", "Agents behaved unsafely in real-tool settings."),
            Source(7, "safety enforced at the protocol level", "Safety is enforced at the protocol level."),
        },
        Themes = new[] { new EvidenceTheme { Id = "T1", Name = "Evaluation Methods and Evidence", Description = "How the mechanisms are evaluated.", Sources = new List<int> { 2, 3, 4, 5, 7 } } },
        BaseFacts = "7 studies.",
    };

    private static EvidenceSource Source(int reference, string value, string quote) =>
        new() { Reference = reference, ReferenceLine = $"Author {reference} (2025). Study {reference}.", Findings = new[] { new EvidenceFinding($"F{reference}.1", value, quote) } };

    [Fact]
    public void AComparativeWithoutTheFigureItsFindingGivesIsSentBack()
    {
        string? problem = ReviewWriter.UnquantifiedFindingProblem(HighRates, RunEvidence(figureFor5: true));
        Assert.NotNull(problem);
        Assert.Contains("reports a result of [2] without its figures", problem);
        // With [2]'s figure in the sentence, [5] is still judged on its own part.
        string withFigure = "The evaluation evidence contrasts 100% consensus accuracy in controlled settings [2] with high unsafe behavior rates in real-tool settings [5].";
        Assert.Contains("reports a result of [5] without its figures", ReviewWriter.UnquantifiedFindingProblem(withFigure, RunEvidence(figureFor5: true)));
        Assert.Contains("reports a result of [3]", ReviewWriter.UnquantifiedFindingProblem("Coverage was higher with generated tests [3].", RunEvidence(false)));
    }

    [Theory]
    // [5] has no figure on file: the prompt rule asks for what was measured, and the check has nothing to give.
    [InlineData("Unsafe behavior rates were high in real-tool settings [5].", false)]
    // The figure is given.
    [InlineData("The protocol reached 100% consensus accuracy with up to 33% Byzantine nodes [2], while agents behaved unsafely in 38% of real-tool episodes [5].", true)]
    // The figure was given earlier, so a later sentence may refer to its size.
    [InlineData("Generated tests raised coverage by 40 to 90 % [3]. This higher coverage came from tests the model wrote for drivers [3].", true)]
    // No result word: a level of autonomy or a high-level design is not a result.
    [InlineData("Agents with a high degree of autonomy need a supervisor [2]. A high-level design separates planning from execution [3].", true)]
    public void OrdinaryResultSentencesPass(string text, bool figureFor5) =>
        Assert.Null(ReviewWriter.UnquantifiedFindingProblem(text, RunEvidence(figureFor5)));
}
