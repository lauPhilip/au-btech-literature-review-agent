using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #1355: the screening cache kept answers after the checks in code, so a new check never reached a cached answer
/// unless the prompt version was raised (the Tasarsu rerun on 528e935 reused 11 answers with the old key-term note). The
/// cache now keeps the answer as the model gave it, and the checks run on every use, on a copy.
/// </summary>
public class CachedScreeningChecksTests
{
    private const string Inclusion = "Studies that describe an agent framework, with some form of evaluation.";

    private static readonly AcademicPaper Paper = new("p1", "An agent framework", "We describe an agent framework for workflows.", "Published: 2025", new() { "A. Author" }, "Journal");

    private const string Answer = """
        {"decision":"Included","reasoning":"Describes and evaluates a framework.","briefSummary":"s","confidence":"high",
         "criteriaParts":[{"part":"describe an agent framework","met":"yes","quote":"We describe an agent framework"},
                          {"part":"with some form of evaluation","met":"yes","quote":"extensive experiments show gains"}]}
        """;

    [Fact]
    public async Task TheAnswerAsReadKeepsTheModelsVerdictsAndTheChecksRunOnACopy()
    {
        var read = await PrismaReviewEngine.ReadPaperAsync(new FakeChatService().RespondsWith(_ => Answer), Paper, Inclusion, "none");
        Assert.Equal("Included", read.Decision);
        Assert.Equal(CriterionParts.Yes, read.CriteriaParts![1].Met);

        var checkedAnswer = PrismaReviewEngine.CheckAnswer(read, Paper, Inclusion);
        Assert.Equal("Excluded", checkedAnswer.Decision);
        Assert.Equal(CriterionParts.Unclear, checkedAnswer.CriteriaParts![1].Met);
        Assert.Equal("Marked unclear in code: the quote was not found in the title or abstract.", checkedAnswer.CriteriaParts[1].Note);

        Assert.Equal("Included", read.Decision);
        Assert.Equal(CriterionParts.Yes, read.CriteriaParts[1].Met);
        Assert.Null(read.CriteriaParts[1].Note);
    }

    [Fact]
    public async Task ACachedAnswerGetsTheSameChecksAsANewOne()
    {
        var read = await PrismaReviewEngine.ReadPaperAsync(new FakeChatService().RespondsWith(_ => Answer), Paper, Inclusion, "none");
        var cached = System.Text.Json.JsonSerializer.Deserialize<ScreeningAnswer>(System.Text.Json.JsonSerializer.Serialize(read))!;
        var fresh = await PrismaReviewEngine.ScreenPaperAsync(new FakeChatService().RespondsWith(_ => Answer), Paper, Inclusion, "none");

        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(fresh), System.Text.Json.JsonSerializer.Serialize(PrismaReviewEngine.CheckAnswer(cached, Paper, Inclusion)));
        Assert.Equal("screening-v16", PrismaReviewEngine.ScreeningPromptVersion);
    }
}
