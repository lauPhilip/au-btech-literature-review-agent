using AuBtechReviewAgent;
using Microsoft.SemanticKernel.ChatCompletion;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// Issue #1037: a rejected answer can be sent back as an edit (prompt, the model's own answer, the problem) instead of the
// whole prompt again. The first call stays the same in both forms, and the resend form stays the default.
public class RetryAsEditTests
{
    public sealed class Answer { public string Text { get; set; } = ""; }

    private static string? NoX(Answer a) => a.Text.Contains('x') ? "the text must not contain x." : null;

    [Fact]
    public async Task TheDefaultFormSendsTheWholePromptAgain()
    {
        var chat = new FakeChatService().Returns("""{"text":"x"}""").Returns("""{"text":"y"}""");

        var answer = await LlmJson.GetAsync<Answer>(chat, "Write.", null, NoX);

        Assert.Equal("y", answer.Text);
        Assert.Equal("Write.", chat.Prompts[0]);
        Assert.Equal(LlmJson.ResendPrompt("Write.", "the text must not contain x."), chat.Prompts[1]);
    }

    [Fact]
    public async Task TheEditFormSendsThePromptTheRejectedAnswerAndTheProblem()
    {
        var histories = new List<ChatHistory>();
        var chat = new FakeChatService()
            .Returns(h => { histories.Add(h); return "Here it is: {\"text\":\"x\"}"; })
            .Returns(h => { histories.Add(h); return """{"text":"y"}"""; });

        Answer answer;
        using (LlmJson.RetryAsEditScope(true))
            answer = await LlmJson.GetAsync<Answer>(chat, "Write.", null, NoX);

        Assert.Equal("y", answer.Text);
        Assert.Equal("Write.", chat.Prompts[0]);
        Assert.Single(histories[0]);
        var edit = histories[1];
        Assert.Equal(3, edit.Count);
        Assert.Equal((AuthorRole.User, "Write."), (edit[0].Role, edit[0].Content));
        Assert.Equal((AuthorRole.Assistant, """{"text":"x"}"""), (edit[1].Role, edit[1].Content));
        Assert.Equal(AuthorRole.User, edit[2].Role);
        Assert.Equal(LlmJson.EditRequest("the text must not contain x."), edit[2].Content);
        Assert.Contains("only this problem fixed", chat.Prompts[1]);
    }

    [Fact]
    public async Task TheEditedAnswerIsJudgedByTheSameValidator()
    {
        var chat = new FakeChatService().Returns("""{"text":"x"}""").Returns("""{"text":"xx"}""");

        using (LlmJson.RetryAsEditScope(true))
        {
            var ex = await Assert.ThrowsAsync<LlmOutputException>(() => LlmJson.GetAsync<Answer>(chat, "Write.", null, NoX));
            Assert.Contains("must not contain x", ex.Message);
        }
        Assert.Equal(2, chat.Prompts.Count);
    }

    [Fact]
    public async Task AnAnswerThatCannotBeReadIsSentBackInTheResendForm()
    {
        var histories = new List<ChatHistory>();
        var chat = new FakeChatService()
            .Returns(h => { histories.Add(h); return "{not json"; })
            .Returns(h => { histories.Add(h); return """{"text":"y"}"""; });

        using (LlmJson.RetryAsEditScope(true))
            await LlmJson.GetAsync<Answer>(chat, "Write.", null, NoX);

        Assert.Single(histories[1]);
        Assert.StartsWith("Write.\n\nYOUR PREVIOUS ANSWER WAS REJECTED: ", chat.Prompts[1]);
    }

    [Fact]
    public async Task ALaterEditUsesTheLatestRejectedAnswer()
    {
        var histories = new List<ChatHistory>();
        var chat = new FakeChatService()
            .Returns(h => { histories.Add(h); return """{"text":"x1"}"""; })
            .Returns(h => { histories.Add(h); return """{"text":"x2"}"""; })
            .Returns(h => { histories.Add(h); return """{"text":"ok"}"""; });

        using (LlmJson.RetryAsEditScope(true))
            await LlmJson.GetAsync<Answer>(chat, "Write.", null, NoX, repairAttempts: 2);

        Assert.Equal(3, histories[2].Count);
        Assert.Equal("""{"text":"x2"}""", histories[2][1].Content);
    }

    [Theory]
    [InlineData(false, "resend")]
    [InlineData(true, "edit")]
    public async Task TheCallLogNamesTheFormOfEachSendBack(bool asEdit, string form)
    {
        var fake = new FakeChatService().Returns("""{"text":"x"}""").Returns("""{"text":"y"}""");
        var recorder = new RecordingChatCompletionService(fake, "fake-model");

        using (LlmJson.RetryAsEditScope(asEdit))
            await LlmJson.GetAsync<Answer>(recorder, "Write.", null, NoX);

        var calls = recorder.Calls;
        Assert.Null(calls[0].RetryForm);
        Assert.Equal(form, calls[1].RetryForm);
        Assert.DoesNotContain("RetryForm", System.Text.Json.JsonSerializer.Serialize(calls[0]));
        Assert.Contains($"\"RetryForm\":\"{form}\"", System.Text.Json.JsonSerializer.Serialize(calls[1]));
    }

    [Fact]
    public async Task TheScopeEndsWithItsBlock()
    {
        using (LlmJson.RetryAsEditScope(true)) Assert.True(LlmJson.RetryAsEdit);
        Assert.False(LlmJson.RetryAsEdit);
        await Task.CompletedTask;
    }
}
