using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// Llm:Provider (#1120): each provider's address, server key name, default models and the model name the methods text
// shows. Mistral stays exactly as before; a model left at Mistral's defaults follows the provider; an unknown provider
// stops the app at startup, a caller's Mistral key is never checked against another provider, and a run
// uses another provider's key only where ModelChoice allows it (#1366).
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
    [InlineData("OpenAI", "", "Mistral", "https://api.mistral.ai/v1")]
    [InlineData("Gemini", "", "Mistral", "https://api.mistral.ai/v1")]
    [InlineData("Anthropic", "", "Mistral", "https://api.mistral.ai/v1")]
    [InlineData("Mistral", "", "Mistral", "https://api.mistral.ai/v1")]
    [InlineData("Mistral", "Anthropic", "Anthropic", "https://api.anthropic.com")]
    [InlineData("Gemini", "gemini", "Gemini", "https://generativelanguage.googleapis.com/v1beta/openai")]
    public async Task ACallersKeyIsCheckedOnlyAgainstItsOwnProvider(string server, string named, string asked, string endpoint)
    {
        var check = new RefuseEveryKey();
        var keys = new UserApiKeys("own-key", Provider: named.Length > 0 ? named : null);
        var refusal = await FormKeyCheck.RefusalAsync(check, new LlmOptions { Provider = server, OfferOtherProviders = true }, keys);
        Assert.Equal(FormKeyCheck.RefusedBy(ModelProvider.Find(asked)!), refusal);
        Assert.Equal((asked, endpoint), check.Asked.Single());
    }

    [Fact]
    public async Task NoKeyIsCheckedForALocalModelOrAProviderThatIsNotOffered()
    {
        var check = new RefuseEveryKey();
        Assert.Null(await FormKeyCheck.RefusalAsync(check, new LlmOptions { Provider = "OpenAICompatible" }, new UserApiKeys("own-key")));
        Assert.Null(await FormKeyCheck.RefusalAsync(check, new LlmOptions(), null));
        Assert.Contains("not offered", await FormKeyCheck.RefusalAsync(check, new LlmOptions { OfferOtherProviders = false }, new UserApiKeys("own-key", Provider: "OpenAI")));
        Assert.Empty(check.Asked);
    }

    [Theory]
    [InlineData("Mistral", "", "", "", false, "Mistral", "mistral-large-latest", "server-mistral", null)]
    [InlineData("Mistral", "", "own", "", false, "Mistral", "mistral-large-latest", "own", null)]
    [InlineData("Mistral", "", "own", "Mistral", false, "Mistral", "mistral-large-latest", "own", null)]
    [InlineData("Mistral", "", "own", "openai", false, "Mistral", "mistral-large-latest", "server-mistral", "not offered")]
    [InlineData("Mistral", "OpenAI", "own", "openai", false, "OpenAI", "gpt-6.2-astra", "own", null)]
    [InlineData("Mistral", "", "own", "OpenAI", true, "OpenAI", "gpt-6.2-astra", "own", null)]
    [InlineData("Mistral", "", "", "Anthropic", true, "Anthropic", "claude-opus-5-5", "server-anthropic", null)]
    [InlineData("Mistral", "", "", "Gemini", true, "Mistral", "mistral-large-latest", "server-mistral", "needs your own")]
    [InlineData("Mistral", "Anthropic", "", "Anthropic", false, "Mistral", "mistral-large-latest", "server-mistral", "needs your own")]
    [InlineData("Mistral", "", "own", "Mistrall", false, "Mistral", "mistral-large-latest", "server-mistral", "not a model provider")]
    [InlineData("Mistral", "", "own", "OpenAICompatible", true, "Mistral", "mistral-large-latest", "server-mistral", "your own computer")]
    [InlineData("OpenAI", "", "own", "", false, "Mistral", "mistral-large-latest", "own", null)]
    [InlineData("OpenAI", "", "", "", false, "OpenAI", "gpt-6.2-astra", "server-openai", null)]
    [InlineData("OpenAICompatible", "", "own", "OpenAI", true, "OpenAICompatible", "local-model", "", null)]
    public void ARunUsesTheProviderAndKeyItMayUse(string server, string preview, string own, string named, bool developer,
        string provider, string model, string key, string? refusal)
    {
        var options = new LlmOptions { Provider = server, Model = server == "OpenAICompatible" ? "local-model" : "mistral-large-latest", FastModel = "mistral-small-latest" }.WithProviderDefaults();
        options.OfferOtherProviders = preview.Length > 0;
        var serverKeys = new Dictionary<string, string> { ["OpenAI"] = "server-openai", ["Anthropic"] = "server-anthropic" };
        string serverKey = server == "OpenAICompatible" ? "" : "server-" + server.ToLowerInvariant();
        var keys = new UserApiKeys(own.Length > 0 ? own : null, Provider: named.Length > 0 ? named : null) { ServerSourceKeys = developer };

        var choice = ModelChoice.For(options, serverKey, serverKeys, keys);

        Assert.Equal(provider, choice.Options.Provider);
        Assert.Equal(model, choice.Options.Model);
        Assert.Equal(key, choice.Key);
        if (refusal == null) Assert.Null(choice.Refusal);
        else Assert.Contains(refusal, choice.Refusal);
        if (key.Length > 0) Assert.DoesNotContain(key, choice.ToString());
    }

    [Theory]
    [InlineData(false, "http://localhost:11434/v1", "llama3.1", "your own computer")]
    [InlineData(true, "file:///etc/passwd", "llama3.1", "address of your local model server")]
    [InlineData(true, "", "llama3.1", "address of your local model server")]
    [InlineData(true, "http://localhost:11434/v1/", "", "name of your local model")]
    [InlineData(true, "http://localhost:11434/v1/", "llama3.1", null)]
    public async Task ALocalModelIsUsedOnlyWhereTheServerAllowsIt(bool allowed, string url, string model, string? refusal)
    {
        var server = new LlmOptions { AllowLocalModels = allowed, FastModel = "mistral-small-latest" };
        var keys = new UserApiKeys("", Provider: "OpenAICompatible", LocalBaseUrl: url, LocalModel: model);

        var choice = ModelChoice.For(server, "server-mistral", null, keys);

        Assert.Equal(allowed, ModelChoice.Offered(server).Contains(ModelProvider.OpenAICompatible));
        if (refusal != null)
        {
            Assert.Contains(refusal, choice.Refusal);
            Assert.Same(server, choice.Options);
            return;
        }
        Assert.Null(choice.Refusal);
        Assert.Equal(("OpenAICompatible", "http://localhost:11434/v1", "llama3.1", "", ""), (choice.Options.Provider, choice.Options.BaseUrl, choice.Options.Model, choice.Options.FastModel, choice.Key));
        Assert.Equal("http://localhost:11434/v1", LlmFactory.Endpoint(choice.Options));
        Assert.False(choice.Options.ProviderProfile.Tested);
        var check = new RefuseEveryKey();
        Assert.Null(await FormKeyCheck.RefusalAsync(check, server, keys with { MistralApiKey = "local-key" }));
        Assert.Empty(check.Asked);
        Assert.Equal("mistral-large-latest", server.Model);
    }

    [Fact]
    public void AnotherProvidersSettingsKeepTheServersButNotItsModelNames()
    {
        var server = new LlmOptions { FastModel = "mistral-small-latest", SecondScreenerModel = "magistral-medium-latest", ReasoningEffort = "medium", QualityParallelism = 5, OfferOtherProviders = false };
        var claude = server.ForProvider(ModelProvider.Anthropic);
        Assert.Equal(("claude-opus-5-5", "claude-haiku-5-5", "", "medium", 5), (claude.Model, claude.FastModel, claude.SecondScreenerModel, claude.ReasoningEffort, claude.QualityParallelism));
        Assert.Equal("", new LlmOptions().ForProvider(ModelProvider.Gemini).FastModel);
        Assert.Same(server, server.ForProvider(ModelProvider.Mistral));
        Assert.Equal("mistral-large-latest", server.Model);
        Assert.Equal(new[] { "Mistral" }, ModelChoice.Offered(server).Select(p => p.Name));
        server.OfferOtherProviders = true;
        Assert.Equal(new[] { "Mistral", "OpenAI", "Gemini", "Anthropic" }, ModelChoice.Offered(server).Select(p => p.Name));
    }

    private sealed class RefuseEveryKey : IMistralKeyCheck
    {
        public List<(string Provider, string Endpoint)> Asked { get; } = new();

        public Task<bool> IsRefusedAsync(string endpoint, string key, CancellationToken cancellationToken = default) => Task.FromResult(true);

        public Task<bool> IsRefusedAsync(ModelProvider provider, string endpoint, string key, CancellationToken cancellationToken = default)
        {
            Asked.Add((provider.Name, endpoint));
            return Task.FromResult(true);
        }
    }
}
