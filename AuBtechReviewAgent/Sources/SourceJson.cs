using System.Text.Json;

namespace AuBtechReviewAgent;

// Reads the fields of a source's JSON answer safely: a field of the wrong type, a number that is not a whole int or text
// that is not valid Unicode (a lone surrogate) gives an empty value instead of an exception, as one odd field must not
// cost the search every record of the answer (issue #816). Web keeps a record's addresses to http(s) (rule 7 of
// AGENTS.md). Public for unit tests.
public static class SourceJson
{
    public static string Text(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String) return "";
        try { return value.GetString() ?? ""; }
        catch (InvalidOperationException) { return ""; }
    }

    public static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? Text(v) : "";

    public static string Name(JsonProperty property)
    {
        try { return property.Name; }
        catch (InvalidOperationException) { return ""; }
    }

    public static int? Int(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? Int(v) : null;

    public static int? Int(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n) ? n : null;

    public static bool Has(JsonElement e, string name, JsonValueKind kind, out JsonElement value)
    {
        value = default;
        return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out value) && value.ValueKind == kind;
    }

    public static string? Web(string? address) => PrismaReviewEngine.IsWebAddress(address) ? address : null;
}
