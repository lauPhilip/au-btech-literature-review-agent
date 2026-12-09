using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #942: a validator is told when it checks the answer to the last try, because a problem it returns then fails the
/// call. In run 07eda61c two hard problems took the discussion's first tries, and a soft send-back on the last one lost it.
/// </summary>
public class LastTryTests
{
    public sealed class Answer { public string Text { get; set; } = ""; }

    [Fact]
    public async Task OnlyTheLastTryIsMarkedLast()
    {
        var chat = new FakeChatService().Returns("""{"text":"a"}""").Returns("""{"text":"b"}""").Returns("""{"text":"c"}""");
        var seen = new List<(string, bool)>();

        var answer = await LlmJson.GetAsync<Answer>(chat, "Answer.", null, (TryValidator<Answer>)((a, last) =>
        {
            seen.Add((a.Text, last));
            return last ? null : "try again.";
        }), repairAttempts: 2);

        Assert.Equal("c", answer.Text);
        Assert.Equal(new[] { ("a", false), ("b", false), ("c", true) }, seen);
    }

    [Fact]
    public async Task AProblemOnTheLastTryStillFailsTheCall()
    {
        var chat = new FakeChatService().Returns("""{"text":"a"}""").Returns("""{"text":"b"}""");

        var ex = await Assert.ThrowsAsync<LlmOutputException>(() =>
            LlmJson.GetAsync<Answer>(chat, "Answer.", null, (TryValidator<Answer>)((_, _) => "never good."), repairAttempts: 1));

        Assert.Contains("never good.", ex.Message);
        Assert.Equal(2, chat.Prompts.Count);
    }

    [Fact]
    public async Task AnAnswerThatCannotBeReadIsNotCheckedSoTheLastFlagFollowsTheTryNotTheCheck()
    {
        // The first answer is broken JSON, so the validator first sees the second, which is the last of two tries.
        var chat = new FakeChatService().Returns("{not json").Returns("""{"text":"b"}""");
        var seen = new List<bool>();

        await LlmJson.GetAsync<Answer>(chat, "Answer.", null, (TryValidator<Answer>)((_, last) => { seen.Add(last); return null; }), repairAttempts: 1);

        Assert.Equal(new[] { true }, seen);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("I could not decide.")]
    public async Task ABlankAnswerIsAskedForAgainWithoutUsingATry(string blank)
    {
        var chat = new FakeChatService().Returns(blank).Returns("""{"text":"a"}""");
        var seen = new List<bool>();

        var answer = await LlmJson.GetAsync<Answer>(chat, "Answer.", null, (TryValidator<Answer>)((_, last) => { seen.Add(last); return null; }), repairAttempts: 0);

        Assert.Equal("a", answer.Text);
        Assert.Equal(new[] { "Answer.", "Answer." }, chat.Prompts);
        Assert.Equal(new[] { true }, seen);
    }

    [Fact]
    public async Task TheSecondBlankAfterASendBackIsAskedWithTheOriginalPromptAndStaysTheLastTry()
    {
        // Kozak run bb47e106 (#1358): a send-back, then a blank on the last try, lost the whole closing.
        var chat = new FakeChatService().Returns("""{"text":"a"}""").Returns("").Returns("").Returns("""{"text":"b"}""");
        var seen = new List<(string, bool)>();

        var answer = await LlmJson.GetAsync<Answer>(chat, "Answer.", null, (TryValidator<Answer>)((a, last) =>
        {
            seen.Add((a.Text, last));
            return last ? null : "try again.";
        }), repairAttempts: 1);

        Assert.Equal("b", answer.Text);
        Assert.Equal(new[] { ("a", false), ("b", true) }, seen);
        Assert.Contains("try again.", chat.Prompts[1]);
        Assert.Equal(chat.Prompts[1], chat.Prompts[2]);
        Assert.Equal("Answer.", chat.Prompts[3]);
    }

    [Fact]
    public async Task AModelThatNeverAnswersStillFailsTheCall()
    {
        var chat = new FakeChatService().Returns("").Returns("").Returns("");

        var ex = await Assert.ThrowsAsync<LlmOutputException>(() =>
            LlmJson.GetAsync<Answer>(chat, "Answer.", null, (TryValidator<Answer>)((_, _) => null), repairAttempts: 0));

        Assert.Contains("not valid JSON", ex.Message);
        Assert.Equal(1 + LlmJson.BlankRetries, chat.Prompts.Count);
    }
}
