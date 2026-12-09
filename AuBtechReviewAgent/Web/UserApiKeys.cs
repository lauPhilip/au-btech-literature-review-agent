using System.Text.Json.Serialization;

namespace AuBtechReviewAgent;

// The keys a caller brings for one run. MistralApiKey holds the key for the model provider named in Provider, and for
// Mistral when Provider is empty (#1366); the name is kept so keys saved in a browser tab before then still read.
// ModelChoice decides which provider and key a run uses. LocalBaseUrl and LocalModel name a local model server (Provider
// OpenAICompatible), used only where the server allows local models (#1403). ServerSourceKeys lets the run fall back to the server's own
// Elsevier and IEEE keys, and to its keys for providers other than its default; only a caller with the developer token
// gets it (the API's X-Dev-Token, or the token typed into the form), so an ordinary user searches Scopus and IEEE Xplore
// with keys they entered themselves (decisions 0019 and 0020). It is never stored or read back with the keys.
public record UserApiKeys(
    string? MistralApiKey = null,
    string? ElsevierApiKey = null,
    string? IeeeApiKey = null,
    string? ScholarApiKey = null,
    string? Provider = null,
    string? LocalBaseUrl = null,
    string? LocalModel = null
)
{
    [JsonIgnore]
    public bool ServerSourceKeys { get; init; }

    [JsonIgnore]
    public bool HasModelKey => !string.IsNullOrWhiteSpace(MistralApiKey);
}
