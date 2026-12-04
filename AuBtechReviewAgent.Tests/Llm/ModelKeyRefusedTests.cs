using System.Net;
using AuBtechReviewAgent;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>A refused model key stops every later call of the run (issue #983).</summary>
public class ModelKeyRefusedTests
{
    // What the model server sent in run 6a2ef2d5, as OpenAICompatibleChatService words it.
    private static HttpOperationException Expired() => new(HttpStatusCode.Unauthorized, "{\"message\":\"Your API key expired on 2026-12-01.\"}",
        "The model server answered 401: Your API key expired on 2026-12-01.", null);

    [Fact]
    public async Task AfterA401NoCallReachesTheModel()
    {
        var fake = new FakeChatService().Throws(Expired()).Returns("{\"ok\":true}");
        var recorder = new RecordingChatCompletionService(fake, "m");

        await Assert.ThrowsAsync<HttpOperationException>(() => recorder.GetChatMessageContentAsync("first"));
        var second = await Assert.ThrowsAsync<ModelKeyRefusedException>(() => recorder.GetChatMessageContentAsync("second"));

        Assert.Single(fake.Prompts);
        Assert.Single(recorder.Calls); // the refused call is on file, the stopped one was never made
        Assert.Equal(1, recorder.Calls[0].Attempts); // a refused key is not retried
        Assert.Equal("2026-12-01", second.ExpiredOn);
        Assert.Equal("2026-12-01", recorder.KeyRefused!.ExpiredOn);
        Assert.True(recorder.AllCallsFailed);
        Assert.Contains("expired on 2026-12-01", recorder.KeyRefused.PlainMessage);
    }

    [Fact]
    public async Task A403WithoutADateSaysRefusedOrExpired()
    {
        var fake = new FakeChatService().Throws(new HttpOperationException(HttpStatusCode.Forbidden, "{}", "The model server answered 403.", null));
        var recorder = new RecordingChatCompletionService(fake, "m");

        await Assert.ThrowsAsync<HttpOperationException>(() => recorder.GetChatMessageContentAsync("p"));

        Assert.Null(recorder.KeyRefused!.ExpiredOn);
        Assert.Equal("The model key was refused or has expired. No further model calls were made. Check the key and start the review again.",
            recorder.KeyRefused.PlainMessage);
    }

    [Fact]
    public async Task OtherFailuresDoNotStopTheCalls()
    {
        var fake = new FakeChatService().Throws(new InvalidOperationException("bad answer")).Returns("{\"ok\":true}");
        var recorder = new RecordingChatCompletionService(fake, "m");

        await Assert.ThrowsAsync<InvalidOperationException>(() => recorder.GetChatMessageContentAsync("p"));
        Assert.True(recorder.AllCallsFailed);
        var answer = await recorder.GetChatMessageContentAsync("p");

        Assert.Equal("{\"ok\":true}", answer.Content);
        Assert.Null(recorder.KeyRefused);
        Assert.False(recorder.AllCallsFailed);
    }

    [Theory]
    [InlineData("Your API key expired on 2026-12-01.", "2026-12-01")]
    [InlineData("key expired 2025-01-31", "2025-01-31")]
    [InlineData("Unauthorized", null)]
    [InlineData(null, null)]
    public void TheExpiryDateIsReadWhenTheServerGivesOne(string? text, string? date) =>
        Assert.Equal(date, ModelKeyRefusedException.ExpiryDate(text));

    [Fact]
    public void ARefusalInsideAnotherErrorIsFound()
    {
        var wrapped = new InvalidOperationException("The coding call failed", Expired());
        Assert.Equal(HttpStatusCode.Unauthorized, ModelKeyRefusedException.From(wrapped)!.Status);
        Assert.Null(ModelKeyRefusedException.From(new HttpOperationException(HttpStatusCode.TooManyRequests, null, "429", null)));
    }
}
