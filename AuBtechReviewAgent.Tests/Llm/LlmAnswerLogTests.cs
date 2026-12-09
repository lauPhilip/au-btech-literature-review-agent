using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// Issue #627, decision 0020: every run keeps the answers the code rejected, with the problem; a developer-token run keeps
// every answer by its prompt's fingerprint; prompts are never kept; the file is gzipped and only written when it has one.
public class LlmAnswerLogTests
{
    public sealed class Answer { public string Text { get; set; } = ""; }

    private static string? NoX(Answer a) => a.Text.Contains('x') ? "the text must not contain x." : null;

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public async Task ARejectedAnswerIsKeptWithItsProblemAndOthersOnlyInADeveloperRun(bool keepAll, int kept)
    {
        var chat = new RecordingChatCompletionService(new FakeChatService().Returns("""{"text":"x"}""").Returns("""{"text":"y"}"""), "m",
            keepAllAnswers: keepAll);

        using (LlmStage.Begin("closing"))
            await LlmJson.GetAsync<Answer>(chat, "Write.", null, NoX);

        var answers = chat.Answers.Answers;
        Assert.Equal(kept, answers.Count);
        var rejected = Assert.Single(answers, a => a.Rejected);
        Assert.Equal(("closing", """{"text":"x"}""", "the text must not contain x."), (rejected.Stage, rejected.Answer, rejected.Problem));
        Assert.Equal(chat.Calls[0].ResponseSha256, rejected.ResponseSha256);
        Assert.Equal(keepAll ? chat.Calls[0].PromptSha256 : null, rejected.PromptSha256);
        Assert.DoesNotContain(answers, a => a.Answer.Contains("Write."));
    }

    [Fact]
    public async Task TheRunsCurrentRecorderKeepsAnswersRejectedThroughAnotherService()
    {
        var recorder = new RecordingChatCompletionService(new FakeChatService(), "m");
        var other = new FakeChatService().Returns("not json").Returns("""{"text":"y"}""");

        using (LlmRecording.Begin(recorder))
            await LlmJson.GetAsync<Answer>(other, "Write.", null, NoX);

        Assert.Equal("not json", Assert.Single(recorder.Answers.Answers).Answer);
    }

    [Fact]
    public async Task TheFileIsWrittenOnlyWithAnAnswerAndReadsBack()
    {
        string folder = Path.Join(Path.GetTempPath(), "answers-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var log = new LlmAnswerLog();
            await log.WriteAsync(folder);
            Assert.Null(LlmAnswerLog.Read(folder));

            log.Rejected("extraction", new string('a', LlmAnswerLog.MaxRejectedChars + 5), "cut off");
            await log.WriteAsync(folder);

            var file = LlmAnswerLog.Read(folder)!;
            Assert.Equal(LlmAnswerLog.KeptRejected, file.Kept);
            var answer = Assert.Single(file.Answers);
            Assert.Equal((LlmAnswerLog.MaxRejectedChars, true), (answer.Answer.Length, answer.Cut));
        }
        finally { Directory.Delete(folder, true); }
    }
}
