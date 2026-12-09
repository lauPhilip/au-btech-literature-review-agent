using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// Llm:Provider (#1120): each provider's address, server key name, default models and the model name the methods text
// shows. Mistral stays exactly as before; a model left at Mistral's defaults follows the provider; an unknown provider
// stops the app at startup, and a caller's Mistral key is never checked against another provider.
public class ModelProviderTests
{
    [Theory]
    [InlineData("Mistral", "https://api.mistral.ai/v1", "MISTRAL_API_KEY", "mistral-large-latest", "mistral-small-latest", "mistral-large-latest (Mistral API)")]
    [InlineData("openai", "https://api.openai.com/v1", "OPENAI_API_KEY", "gpt-6.2-astra", "gpt-6-luna", "gpt-6.2-astra (OpenAI API)")]
    [InlineData("Gemini", "https://generativelanguage.googleapis.com/v1beta/openai", "GEMINI_API_KEY", "gemini-pro-latest", "gemini-flash-latest", "gemini-pro-latest (Gemini API)")]
    [InlineData("Anthropic", "https://api.anthropic.com", "ANTHROPIC_API_KEY", "claude-opus-5-5", "claude-haiku-5-5", "claude-opus-5-5 (Anthropic API)")]
    public void AProviderBringsItsAddressKeyAndModels(string provider, string endpoint, string keySetting, string model, string fast, string display)
    {
        var options = new LlmOptions { Provider = provider, FastModel = "mistral-small-latest" }.WithProviderDefaults();

        Assert.Equal(endpoint, LlmFactory.Endpoint(options));
        Assert.Equal(keySetting, options.ProviderProfile.KeySetting);
        Assert.Equal(model, options.Model);
        Assert.Equal(fast, options.FastModel);
        Assert.Equal(display, options.DisplayName);
        Assert.Equal(endpoint, LlmFactory.Endpoint(options.ForFastModel()));
        var client = LlmFactory.Create(options, "key");
        Assert.Equal(provider == "Anthropic" ? typeof(AnthropicChatService) : typeof(OpenAICompatibleChatService), client.GetType());
    }

    [Fact]
    public void AModelTheSettingsNameIsKept()
    {
        var options = new LlmOptions { Provider = "OpenAI", Model = "gpt-6-luna", FastModel = "" }.WithProviderDefaults();

        Assert.Equal("gpt-6-luna", options.Model);
        Assert.False(options.HasFastModel);
    }

    [Fact]
    public void MistralAndTheOpenAICompatibleServerAreLeftAsTheyAre()
    {
        var mistral = new LlmOptions();
        Assert.Same(mistral, mistral.WithProviderDefaults());
        Assert.True(mistral.IsMistral);

        var local = new LlmOptions { Provider = "OpenAICompatible", BaseUrl = "http://localhost:11434/v1", Model = "llama3.1" };
        Assert.Same(local, local.WithProviderDefaults());
        Assert.Equal("http://localhost:11434/v1", LlmFactory.Endpoint(local));
        Assert.Equal("llama3.1 (OpenAI-compatible endpoint localhost)", local.DisplayName);
    }

    [Theory]
    [InlineData("Mistral", true)]
    [InlineData("OpenAICompatible", true)]
    [InlineData("gemini", true)]
    [InlineData("Mistrall", false)]
    [InlineData("", false)]
    public void AnUnknownProviderStopsTheApp(string provider, bool known)
    {
        var check = Record.Exception(() => new LlmOptions { Provider = provider }.CheckProvider());
        Assert.Equal(known, check == null);
    }

    [Theory]
    [InlineData("OpenAI")]
    [InlineData("Gemini")]
    [InlineData("Anthropic")]
    [InlineData("OpenAICompatible")]
    public async Task ACallersMistralKeyIsNotCheckedAgainstAnotherProvider(string provider)
    {
        var refusal = await FormKeyCheck.RefusalAsync(new RefuseEveryKey(), new LlmOptions { Provider = provider }, new UserApiKeys("own-key"));
        Assert.Null(refusal);
        Assert.NotNull(await FormKeyCheck.RefusalAsync(new RefuseEveryKey(), new LlmOptions(), new UserApiKeys("own-key")));
    }

    private sealed class RefuseEveryKey : IMistralKeyCheck
    {
        public Task<bool> IsRefusedAsync(string endpoint, string key, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
