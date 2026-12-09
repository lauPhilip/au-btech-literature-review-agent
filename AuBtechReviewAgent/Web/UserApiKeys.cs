using System.Text.Json.Serialization;

namespace AuBtechReviewAgent;

// The keys a caller brings for one run. ServerSourceKeys lets the run fall back to the server's own Elsevier and IEEE
// keys; only a caller with the developer token gets it (the API's X-Dev-Token, or the token typed into the form), so
// an ordinary user searches Scopus and IEEE Xplore with keys they entered themselves (decision 2026-12-09). It is never
// stored or read back with the keys.
public record UserApiKeys(
    string? MistralApiKey = null,
    string? ElsevierApiKey = null,
    string? IeeeApiKey = null,
    string? ScholarApiKey = null
)
{
    [JsonIgnore]
    public bool ServerSourceKeys { get; init; }
}
