using System.Text.RegularExpressions;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The subject check (issue #962): in run b0ead76c a paper on semiconductor test planning was included in a review of
/// agentic AI frameworks because "framework" matched the criteria. The screener now says first what the record is about
/// and whether that is the subject of the research questions; a record that is not is excluded as off-topic.
/// </summary>
public class SubjectCheckTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "subject-" + Guid.NewGuid().ToString("N"));
    public void Dispose() => TestFolders.TryDelete(_root);

    private static readonly AcademicPaper Chips = new("CHIPS", "Closed-loop adaptive test planning framework for semiconductor reliability",
        "We propose a closed-loop adaptive test planning framework for the reliability of semiconductor devices.", "2026", new() { "A. Elhagrasy" }, "IEEE Access");

    private static ScreeningAnswer Answer(string decision, string? onSubject, string? about = "semiconductor test planning", string? reason = null) =>
        new() { Decision = decision, Reasoning = "r", BriefSummary = "s", OnSubject = onSubject, RecordSubject = about, ExclusionReason = reason };

    [Fact]
    public void TheSubjectIsFoundInTheTopicAndTheQuestions()
    {
        Assert.Equal("Topic: agents\nRQ1: Which safety mechanisms do agentic AI frameworks use?\nRQ2: How are faults handled?",
            SubjectCheck.ReviewSubject(new[] { " Which safety mechanisms do agentic AI frameworks use? ", "", "How are faults handled?" }, "agents"));
        Assert.Equal("agent loops", SubjectCheck.ReviewSubject(null, " agent loops "));
        Assert.Equal("agent loops", SubjectCheck.ReviewSubject(Array.Empty<string>(), "agent loops"));
        Assert.Equal("RQ1: How are faults handled?", SubjectCheck.ReviewSubject(new[] { "How are faults handled?" }, " "));
    }

    /// <summary>
    /// Issue #982: in run 440d4b47 two agent frameworks were called off-topic because they were not about safety, the focus
    /// of RQ1. The prompt says the subject is the object the topic and questions share, shows the pair from the issue, and
    /// keeps "off-topic" from being read as one of the reviewer's thresholds.
    /// </summary>
    [Fact]
    public void TheSubjectIsTheObjectTheQuestionsShareNotEachQuestionsFocus()
    {
        string procedure = SubjectCheck.Procedure("Topic: agentic AI frameworks\nRQ1: Which safety mechanisms do agentic AI frameworks use?");
        Assert.Contains("the object that the topic and the questions have in common", procedure);
        Assert.Contains("It is not each question's full focus", procedure);
        Assert.Contains("an agent framework with no safety mechanism is \"yes\"", procedure);
        Assert.Contains("a test-planning framework for semiconductor chips is \"no\"", procedure);
        Assert.Contains("exclude it with the reason \"inclusion-not-met\"", procedure);
        Assert.Contains("do not call it a threshold", procedure);
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("yes", "agent frameworks", null)]
    [InlineData("Unclear", "a title only", null)]
    [InlineData("maybe", "agent frameworks", "onSubject must be \"yes\", \"no\" or \"unclear\".")]
    [InlineData("no", " ", "recordSubject must say in a few words what the record itself is about.")]
    public void TheSubjectFieldsAreOptionalButCheckedWhenGiven(string? onSubject, string? about, string? problem) =>
        Assert.Equal(problem, SubjectCheck.Problem(Answer("Excluded", onSubject, about)));

    [Fact]
    public void ARecordFoundOffTheSubjectIsExcludedInCodeAsOffTopic()
    {
        var included = SubjectCheck.Apply(Answer("Included", "NO"));
        Assert.Equal(("Excluded", ExclusionReasons.OffTopic, "no"), (included.Decision, included.ExclusionReason, included.OnSubject));
        Assert.StartsWith("(Excluded in code as off-topic: the screener found that what the record is about (\"semiconductor test planning\") is not the subject", included.Reasoning);

        var otherReason = SubjectCheck.Apply(Answer("Excluded", "no", reason: ExclusionReasons.InclusionNotMet));
        Assert.Equal(ExclusionReasons.OffTopic, otherReason.ExclusionReason);
        Assert.Contains("(the screener gave \"inclusion-not-met\")", otherReason.Reasoning);

        Assert.Equal("r", SubjectCheck.Apply(Answer("Excluded", "no", reason: ExclusionReasons.OffTopic)).Reasoning);
        var onSubject = SubjectCheck.Apply(Answer("Included", "yes", "agent frameworks"));
        Assert.Equal(("Included", "r"), (onSubject.Decision, onSubject.Reasoning));
        Assert.Equal("Included", SubjectCheck.Apply(Answer("Included", null, null)).Decision);
    }

    [Fact]
    public void ThePromptChecksTheSubjectBeforeTheCriteriaAndOnlyWithASubject()
    {
        foreach (bool second in new[] { false, true })
        {
            string prompt = PrismaReviewEngine.ScreeningPrompt(Chips, "agent frameworks", "none", second, "RQ1: Which safety mechanisms do agentic AI frameworks use?");
            int check = prompt.IndexOf("SUBJECT CHECK", StringComparison.Ordinal);
            Assert.True(check > prompt.IndexOf("PAPER TARGET DATA", StringComparison.Ordinal));
            Assert.True(check < prompt.IndexOf(PrismaReviewEngine.ScreeningProcedure(second).Trim(), StringComparison.Ordinal));
            Assert.Contains("RQ1: Which safety mechanisms do agentic AI frameworks use?", prompt);
            Assert.Contains("\"onSubject\"", prompt);
        }
        string without = PrismaReviewEngine.ScreeningPrompt(Chips, "agent frameworks", "none", false);
        Assert.DoesNotContain("SUBJECT CHECK", without);
        Assert.DoesNotContain("onSubject", without);
    }

    [Fact]
    public void TheMultivocalScreeningHasNoSubjectCheck()
    {
        foreach (bool formal in new[] { false, true })
            foreach (bool second in new[] { false, true })
                Assert.DoesNotContain("SUBJECT CHECK", MultivocalScreener.Template(formal, second));
    }

    [Fact]
    public async Task AnAnswerThatKeepsAnOffSubjectRecordIsExcludedInCode()
    {
        var chat = new FakeChatService().Returns("""{"decision":"Included","reasoning":"It describes a framework.","briefSummary":"s","recordSubject":"semiconductor reliability testing","onSubject":"no"}""");
        var answer = await PrismaReviewEngine.ScreenPaperAsync(chat, Chips, "agent frameworks", "none", reviewSubject: "RQ1: Which safety mechanisms do agentic AI frameworks use?");
        Assert.Equal(("Excluded", ExclusionReasons.OffTopic, "semiconductor reliability testing"), (answer.Decision, answer.ExclusionReason, answer.RecordSubject));
        Assert.Single(chat.Prompts);
    }

    [Fact]
    public async Task ABadSubjectAnswerIsSentBack()
    {
        var chat = new FakeChatService()
            .Returns("""{"decision":"Excluded","reasoning":"r","briefSummary":"s","onSubject":"perhaps"}""")
            .Returns("""{"decision":"Excluded","reasoning":"r","briefSummary":"s","exclusionReason":"off-topic","recordSubject":"chip testing","onSubject":"no"}""");
        var answer = await PrismaReviewEngine.ScreenPaperAsync(chat, Chips, "agent frameworks", "none", reviewSubject: "agents");
        Assert.Equal(("no", ExclusionReasons.OffTopic), (answer.OnSubject, answer.ExclusionReason));
        Assert.Equal(2, chat.Prompts.Count);
    }

    [Fact]
    public async Task ARunScreensAgainstTheQuestionsAndKeepsTheSubjectCheckOnFile()
    {
        var prompts = new List<string>();
        string Respond(string prompt)
        {
            if (!prompt.Contains("Evaluate the following academic paper")) return PipelineTests.Respond(prompt);
            lock (prompts) prompts.Add(prompt);
            string title = Regex.Match(prompt, @"- Title: (.*)").Groups[1].Value.Trim();
            // Both screeners keep the crop paper on the criteria's words, but find that it is not about the questions' subject.
            return title == "Crop yields in wheat"
                ? """{"decision":"Included","reasoning":"Mentions an agent.","briefSummary":"C","confidence":"high","recordSubject":"wheat crop yields","onSubject":"no"}"""
                : """{"decision":"Included","reasoning":"Agents.","briefSummary":"A","confidence":"high","recordSubject":"agent loops","onSubject":"yes"}""";
        }
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions())
        {
            WorkspaceRoot = Path.Join(_root, "runs"),
            ChatFactory = _ => new FakeChatService().RespondsWith(Respond),
            SourceFactory = _ => new PipelineTests.FakeSource(),
            Cache = ReviewCache.Disabled,
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        };
        var request = new ReviewRequest("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 3,
            SelectedSources: new[] { "arxiv" }, SearchStrings: Array.Empty<string>(), ResearchQuestions: new[] { "How do agent loops stay safe?" });
        var runId = Guid.NewGuid();
        await engine.RunReviewAsync(runId, request);
        var state = engine.LoadState(runId)!;

        Assert.NotEmpty(prompts);
        Assert.All(prompts, p => Assert.Contains("RQ1: How do agent loops stay safe?", p));
        var crop = state.Phases.Screening.Single(l => l.Title == "Crop yields in wheat");
        Assert.Equal(("Excluded", ExclusionReasons.OffTopic), (crop.Decision, crop.ExclusionReason));
        Assert.Equal(("wheat crop yields", "no", "wheat crop yields", "no"), (crop.RecordSubject, crop.OnSubject, crop.SecondRecordSubject, crop.SecondOnSubject));
        Assert.StartsWith("(Excluded in code as off-topic", crop.Reasoning);
        var loops = state.Phases.Screening.Single(l => l.Title == "Agent loops for safe orchestration");
        Assert.Equal(("Included", "yes"), (loops.Decision, loops.OnSubject));
    }
}
