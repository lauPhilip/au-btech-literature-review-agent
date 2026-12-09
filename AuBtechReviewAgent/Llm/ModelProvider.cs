using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The model providers a review can run on (issue #1120, decision 0020), chosen with Llm:Provider. Each profile holds the
// provider's address (the OpenAI chat completions format, or Anthropic's Messages API for Claude, #1365), the
// configuration name of the server's key, the models used when the settings name none (the main model for reasoning and
// writing, the fast one for the narrow checks, as decision 0001 does for Mistral), and the page where a user creates a
// key. Mistral is the default and stays as it was. OpenAICompatible is any other server in the OpenAI format, such as a
// local Ollama, reached through Llm:BaseUrl with Llm:ApiKey. The default models are the providers' own names on
// 9 December 2026; a deployment sets Llm:Model and Llm:FastModel to pin others. A name that is not in the list is refused
// at startup, so a mistyped provider never sends a key elsewhere. Tested says whether TraceableAI's own benchmark reviews
// ran on the provider: Mistral only on 9 December 2026 (decision 0024); the others are offered labelled as not tested.
public sealed record ModelProvider(string Name, string Label, string BaseUrl, string KeySetting, string DefaultModel, string DefaultFastModel, string KeyPage)
{
    public static readonly ModelProvider Mistral = new("Mistral", "Mistral API", LlmFactory.MistralBaseUrl, "MISTRAL_API_KEY",
        "mistral-large-latest", "mistral-small-latest", "https://console.mistral.ai/api-keys");

    public static readonly ModelProvider OpenAI = new("OpenAI", "OpenAI API", "https://api.openai.com/v1", "OPENAI_API_KEY",
        "gpt-6.2-astra", "gpt-6-luna", "https://platform.openai.com/api-keys");

    public static readonly ModelProvider Gemini = new("Gemini", "Gemini API", "https://generativelanguage.googleapis.com/v1beta/openai", "GEMINI_API_KEY",
        "gemini-pro-latest", "gemini-flash-latest", "https://aistudio.google.com/apikey");

    public static readonly ModelProvider Anthropic = new("Anthropic", "Anthropic API", "https://api.anthropic.com", "ANTHROPIC_API_KEY",
        "claude-opus-5-5", "claude-haiku-5-5", "https://platform.claude.com/settings/keys");

    public static readonly ModelProvider OpenAICompatible = new("OpenAICompatible", "OpenAI-compatible endpoint", "", "", "", "", "");

    public static readonly IReadOnlyList<ModelProvider> All = new[] { Mistral, OpenAI, Gemini, Anthropic, OpenAICompatible };

    public static ModelProvider? Find(string? name) =>
        All.FirstOrDefault(p => p.Name.Equals((name ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    public bool IsHosted => BaseUrl.Length > 0;

    public bool Tested => this == Mistral;
}
