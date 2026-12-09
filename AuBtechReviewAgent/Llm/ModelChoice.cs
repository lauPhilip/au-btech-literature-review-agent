using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// Which provider and key one run uses (issue #1366, decision 0020). A caller names a provider with their key; a key with
// no provider is a Mistral key, as before. The server's own provider takes the caller's key, or the server's key when
// none is given. Another provider takes the caller's key only when the server offers it (LlmOptions.Offers: Mistral, the
// server's provider, and the others unless Llm:OfferOtherProviders is off), and the server's key for it only on a developer-token
// run (ServerSourceKeys), as decision 0019 does for Elsevier and IEEE. Anything else is refused with a plain reason
// before a run starts, and never falls back to the server's key. A server on an OpenAI-compatible endpoint, such as a
// local model, always uses that endpoint, so a caller's key is not sent anywhere. The key is never written to a file.
// A caller may name their own local model server (OpenAICompatible with an http(s) address and a model name) only where
// Llm:AllowLocalModels is on, in a self-hosted or Docker install (#1403, decision 0024); its key is optional.
public sealed record ModelChoice(LlmOptions Options, string Key, string? Refusal = null)
{
    public ModelProvider Provider => Options.ProviderProfile;

    public bool Refused => Refusal != null;

    public override string ToString() => $"ModelChoice {{ {Options.Provider}, key hidden }}";

    public static ModelChoice For(LlmOptions server, string serverKey, IReadOnlyDictionary<string, string>? serverKeys, UserApiKeys? keys)
    {
        if (server.IsOpenAICompatible) return new(server, serverKey);
        string own = keys?.HasModelKey == true ? keys.MistralApiKey!.Trim() : "";
        string named = keys?.Provider?.Trim() ?? "";
        var asked = named.Length == 0 ? own.Length > 0 ? ModelProvider.Mistral : server.ProviderProfile : ModelProvider.Find(named);
        if (asked == ModelProvider.OpenAICompatible) return Local(server, serverKey, keys!, own);
        if (asked is not { IsHosted: true }) return new(server, serverKey, NotAProvider(named));
        if (asked == server.ProviderProfile) return new(server, own.Length > 0 ? own : serverKey);
        bool developer = keys?.ServerSourceKeys == true;
        if (own.Length > 0)
            return server.Offers(asked) || developer ? new(server.ForProvider(asked), own) : new(server, serverKey, NotOffered(server, asked));
        if (developer && serverKeys != null && serverKeys.TryGetValue(asked.Name, out var key) && !string.IsNullOrWhiteSpace(key))
            return new(server.ForProvider(asked), key);
        return new(server, serverKey, NeedsKey(asked));
    }

    public static IReadOnlyList<ModelProvider> Offered(LlmOptions server) =>
        server.IsOpenAICompatible ? new[] { server.ProviderProfile }
        : ModelProvider.All.Where(p => server.Offers(p) || (p == ModelProvider.OpenAICompatible && server.AllowLocalModels)).ToList();

    public const string LocalOff = "A local model can only be used when TraceableAI runs on your own computer or in your own Docker install. Run it there, or use a key for a hosted provider.";

    private static ModelChoice Local(LlmOptions server, string serverKey, UserApiKeys keys, string own)
    {
        if (!server.AllowLocalModels) return new(server, serverKey, LocalOff);
        string url = keys.LocalBaseUrl?.Trim().TrimEnd('/') ?? "";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps))
            return new(server, serverKey, "Give the address of your local model server, such as http://localhost:11434/v1 for Ollama.");
        string model = keys.LocalModel?.Trim() ?? "";
        if (model.Length == 0) return new(server, serverKey, "Give the name of your local model, such as llama3.1.");
        return new(server.ForLocal(url, model, own), own);
    }

    private static string NotAProvider(string named) =>
        $"\"{(named.Length <= 40 ? named : named[..40] + "…")}\" is not a model provider. Use one of: {string.Join(", ", ModelProvider.All.Where(p => p.IsHosted).Select(p => p.Name))}.";

    private static string NotOffered(LlmOptions server, ModelProvider asked) =>
        $"{asked.Label} is not offered on this server. Use a key for one of: {string.Join(", ", Offered(server).Select(p => p.Name))}.";

    private static string NeedsKey(ModelProvider asked) =>
        $"A review on {asked.Label} needs your own {asked.Name} key. The server's key is only for its default provider.";
}
