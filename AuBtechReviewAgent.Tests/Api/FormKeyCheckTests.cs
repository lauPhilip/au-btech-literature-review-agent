using AuBtechReviewAgent;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #983: runs af89469e and cdcc827d were started from the web form with an expired key, because only the API
/// asked Mistral about a key first (#856). The form now asks too, before the run takes a place in the line.
/// </summary>
public class FormKeyCheckTests
{
    private static readonly LlmOptions Mistral = new() { OfferOtherProviders = false };

    [Fact]
    public async Task ARefusedOwnKeyStopsTheStartWithAPlainMessage()
    {
        var check = new FakeMistralKeyCheck();
        check.Refuse("expired-key");

        string? refusal = await FormKeyCheck.RefusalAsync(check, Mistral, new UserApiKeys("expired-key"));

        Assert.Equal(FormKeyCheck.Refused, refusal);
        Assert.Contains("Mistral refused your key", refusal);
        Assert.Equal(new[] { "expired-key" }, check.Asked);
    }

    [Fact]
    public async Task AWorkingKeyNoOwnKeyOrALocalModelStartsAsBefore()
    {
        var check = new FakeMistralKeyCheck();
        check.Refuse("expired-key");

        Assert.Null(await FormKeyCheck.RefusalAsync(check, Mistral, new UserApiKeys("good-key")));
        Assert.Null(await FormKeyCheck.RefusalAsync(check, Mistral, new UserApiKeys()));
        Assert.Null(await FormKeyCheck.RefusalAsync(check, Mistral, null));
        Assert.Null(await FormKeyCheck.RefusalAsync(check, new LlmOptions { Provider = "OpenAICompatible" }, new UserApiKeys("expired-key")));
        Assert.Equal(new[] { "good-key" }, check.Asked); // no own key and a local model ask Mistral nothing

        var developer = new UserApiKeys("openai-key", Provider: "OpenAI") { ServerSourceKeys = true };
        Assert.Null(await FormKeyCheck.RefusalAsync(check, Mistral, developer));
        Assert.Contains("not offered", await FormKeyCheck.RefusalAsync(check, Mistral, developer with { ServerSourceKeys = false }));
        Assert.Contains("needs your own", await FormKeyCheck.RefusalAsync(check, new LlmOptions { OfferOtherProviders = true }, new UserApiKeys(Provider: "OpenAI")));
        Assert.Equal(new[] { "good-key", "openai-key" }, check.Asked);
    }

    [Fact]
    public void TheCheckIsThereWithTheApiSwitchedOff()
    {
        // Production runs with Api:Enabled off, which is why the form never had the check.
        using var factory = new WebApplicationFactory<Program>();
        using var host = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Api:Enabled", "false");
            b.UseSetting("MISTRAL_API_KEY", "server-key");
        });
        Assert.IsType<MistralKeyCheck>(host.Services.GetRequiredService<IMistralKeyCheck>());
    }
}
