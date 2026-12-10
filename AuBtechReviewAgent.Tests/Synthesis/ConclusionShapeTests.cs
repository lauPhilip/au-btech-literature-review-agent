using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #968: the conclusion is one or two paragraphs of flowing prose that answer the research questions in turn,
/// without them as headings, labels or a list, and that state only what the results and the discussion found. Issue
/// #1201: it answers every question, since it stands in for the printed answers.
/// </summary>
public class ConclusionShapeTests
{
    private static readonly string[] Questions = { "How do agent loops recover from tool failures?", "Which oversight mechanisms do agent frameworks use?" };

    private const string Known =
        "Agent loops recover from tool failures through supervisor checks and retries [1]. Agent frameworks log every action for human audit [2]. " +
        "The evidence is a single simulation study and one case study of moderate certainty.";

    private const string Prose =
        "On the evidence of a single simulation study, agent loops may recover from tool failures through supervisor checks and retries. " +
        "For oversight, agent frameworks log every action for human audit, as a case study suggests.";

    [Fact]
    public void ProseThatAnswersTheQuestionsInTurnFromWhatWasFoundPasses()
    {
        Assert.Null(ReviewWriter.ConclusionShapeProblem(Prose, Questions, Known));
        Assert.Null(ReviewWriter.ConclusionShapeProblem(Prose.Replace(" For oversight", "\n\nFor oversight"), Questions, Known));
    }

    [Theory]
    [InlineData("RQ1: agent loops may recover through supervisor checks.", "labels an answer with \"RQ1\"")]
    [InlineData("Research question 2 is answered by audit logs.", "labels an answer with \"Research question 2\"")]
    [InlineData("**How do agent loops recover?** Through supervisor checks.", "list item or a heading")]
    [InlineData("Agent loops recover in two ways:\n- supervisor checks\n- retries", "list item or a heading")]
    [InlineData("How do agent loops recover? Through supervisor checks.", "repeats none of them")]
    [InlineData("As to how do agent loops recover from tool failures, supervisor checks help.", "repeats the research question")]
    public void ALabelAListOrARepeatedQuestionIsSentBack(string conclusion, string expected) =>
        Assert.Contains(expected, ReviewWriter.ConclusionShapeProblem(conclusion, Questions, Known));

    [Fact]
    public void MoreThanTwoParagraphsANewReferenceANewClaimOrAMissedQuestionAreSentBack()
    {
        Assert.Contains("3 paragraphs", ReviewWriter.ConclusionShapeProblem("Agent loops recover.\n\nFrameworks log actions.\n\nAudit helps.", Questions, Known));
        Assert.Contains("cites [3], which the results and the discussion do not cite", ReviewWriter.ConclusionShapeProblem("Agent loops recover through supervisor checks [3].", Questions, Known));

        // Run b0ead76c: the closing paragraph added the review's own reading, which no part before it says.
        string added = Prose + " Together, these suggest a potential pattern of embedding fault tolerance directly within operational decision loops.";
        Assert.Contains("uses words that no part before it uses (potential, pattern, embedding", ReviewWriter.ConclusionShapeProblem(added, Questions, Known));

        // Issue #1201, run 71a8ec8c: the conclusion answered the first question and left out the others.
        const string firstOnly = "On the evidence of a single simulation study, agent loops may recover from tool failures through supervisor checks and retries. " +
            "The retries rest on a single simulation study.";
        Assert.Contains("does not answer research question 2 (\"Which oversight mechanisms do agent frameworks use?\")", ReviewWriter.ConclusionShapeProblem(firstOnly, Questions, Known));
        Assert.Empty(ReviewWriter.UnansweredQuestions(firstOnly, Questions.Take(1).ToList()));
        Assert.Equal(new[] { 1 }, ReviewWriter.UnansweredQuestions(firstOnly, Questions));
        Assert.Empty(ReviewWriter.UnansweredQuestions(Prose, Questions));
    }

    // Issue #1512, Razaq run 6e0e730a: "models" in "large language models" stood for RQ4, which the conclusion never
    // answered, while the certainty sentence after it still rated "the fourth question".
    private static readonly string[] RazaqQuestions =
    {
        "How can the integration of LLMs and KGs enhance fault diagnosis processes in the manufacturing industry?",
        "What are the challenges in existing fault diagnosis, and how can they be mitigated?",
        "How can data from diverse sources be integrated and managed using LLMs and KGs for fault diagnosis?",
        "Which models and configurations of LLMs and KGs give the most accurate and efficient results for fault diagnosis?",
    };

    private static readonly string[] RazaqAnswers =
    {
        "A causal reasoning fault diagnosis method integrating causal networks, large models, and knowledge graphs enabled large models to achieve causal traceability and root cause localization [1], while event knowledge graphs were associated with reduced hallucinations and interpretable reasoning paths [2]. Agent-based architectures were associated with automated fault handling and corrective actions with minimal human intervention [3].",
        "Existing LLM-based systems were associated with occasional hallucinations and reliance on PCA-selected features [4], and with challenges in linking observations to fault codes from technical manuals [5]. Knowledge graph integration was associated with mitigating these limitations, as a multi-level knowledge graph with Bayes reasoning achieved 91.1% accuracy under missing input features [6], and structured agentic frameworks were associated with improved fault localization compared to black-box LLM approaches [7].",
        "Multi-source data were integrated through multi-level knowledge graphs built using multi-source data fusion models [6] and through agent-based architectures that process multi-type sensor data via edge computing [8]. Knowledge extraction strategies included domain ontologies integrating fault knowledge from cases, repair manuals, and maintenance logs [9], and LLM-based frameworks using zero-shot prompts to construct fault knowledge graphs from operational data [10].",
        "A causal network-enhanced large model knowledge graph achieved 99.7% root cause localization accuracy [1], and a joint knowledge graph and large language model achieved 98.5% accuracy in aviation assembly [11]. Knowledge graph-embedded large language models achieved 97.50% accuracy [12], and cross-domain bearing fault diagnosis frameworks reached an average accuracy of 98.36% [13].",
    };

    private const string RazaqObjective =
        "To find out how the integration of large language models and knowledge graphs can improve fault diagnosis in the manufacturing industry";

    private const string RazaqConclusion =
        "The integration of large language models and knowledge graphs may enhance fault diagnosis in manufacturing by enabling causal traceability and root cause localization, reducing hallucinations through event knowledge graphs, and supporting automated fault handling via agent-based architectures. " +
        "Existing LLM-based systems may face challenges such as hallucinations and difficulty linking observations to fault codes, which knowledge graph integration may mitigate through structured reasoning and improved fault localization.\n\n" +
        "Multi-source data may be integrated through multi-level knowledge graphs and agent-based architectures, while knowledge extraction may use domain ontologies or zero-shot LLM prompts.";

    [Fact]
    public void AnAnswerWhoseOwnWordsTheConclusionNeverUsesIsMissed()
    {
        Assert.Empty(ReviewWriter.UnansweredQuestions(RazaqConclusion, RazaqQuestions));
        Assert.Equal(new[] { 3 }, ReviewWriter.UnansweredQuestions(RazaqConclusion, RazaqQuestions, RazaqAnswers, RazaqObjective));
        Assert.Contains("does not answer research question 4", ReviewWriter.ConclusionShapeProblem(RazaqConclusion, RazaqQuestions,
            RazaqObjective + "\n" + string.Join("\n", RazaqAnswers), RazaqAnswers, RazaqObjective));

        string withFourth = RazaqConclusion + " Joint and embedded configurations of knowledge graphs and large language models reached the highest accuracy, in aviation assembly and bearing diagnosis.";
        Assert.Empty(ReviewWriter.UnansweredQuestions(withFourth, RazaqQuestions, RazaqAnswers, RazaqObjective));

        // An answer that cites nothing (the review cannot answer the question) asks nothing of the conclusion.
        var uncited = RazaqAnswers.Take(3).Append("None of the findings of the included studies bears on this question.").ToList();
        Assert.Empty(ReviewWriter.UnansweredQuestions(RazaqConclusion, RazaqQuestions, uncited, RazaqObjective));
    }

    [Fact]
    public void TheConclusionIsPrintedAsOneParagraph() =>
        Assert.Equal("First answer. Second answer. Third answer.", ReviewWriter.OneParagraph("First answer.\n\n Second answer.\n \nThird answer.\n"));

    [Fact]
    public void TheRuleIsOffByDefaultAndNamesWhatCodeChecks()
    {
        Assert.False(new WritingProfile().ConclusionAnswersQuestions);
        string rule = ReviewWriter.ConclusionProseRule(true);
        Assert.Contains("one or two paragraphs of flowing prose", rule);
        Assert.Contains("answering the research questions in turn, in their order", rule);
        Assert.Contains("never label an answer with its id (such as \"RQ1\")", rule);
        Assert.DoesNotContain("research questions", ReviewWriter.ConclusionProseRule(false));
    }
}
