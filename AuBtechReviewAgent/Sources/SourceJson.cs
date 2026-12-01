using System.Text.Json;

namespace AuBtechReviewAgent;

/// <summary>
/// Reads the fields of a source's JSON answer so that a field of the wrong type, a number that is not a whole number or
/// text that is not valid Unicode gives an empty value instead of an exception: one odd field must not cost the search
/// every record of the answer (issue #816). Also keeps the addresses of a record to web addresses (rule 7 of AGENTS.md).
/// Public for unit tests.
/// </summary>
public static class SourceJson
{
    /// <summary>The text of a string value; "" for any other kind of value and for a string that is not valid Unicode (a lone surrogate).</summary>
    public static string Text(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String) return "";
        try { return value.GetString() ?? ""; }
        catch (InvalidOperationException) { return ""; }
    }

    /// <summary>The text of the string property <paramref name="name"/>; "" when there is none or it is not a string.</summary>
    public static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? Text(v) : "";

    /// <summary>The name of a property; "" when it is not valid Unicode.</summary>
    public static string Name(JsonProperty property)
    {
        try { return property.Name; }
        catch (InvalidOperationException) { return ""; }
    }

    /// <summary>The whole number of the property; null when there is none or it is not a whole number in the range of an int.</summary>
    public static int? Int(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? Int(v) : null;

    /// <summary>The whole number of the value; null when it is not a number or does not fit an int.</summary>
    public static int? Int(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n) ? n : null;

    /// <summary>The property as an object or an array of the given kind; false when there is none or it is of another kind.</summary>
    public static bool Has(JsonElement e, string name, JsonValueKind kind, out JsonElement value)
    {
        value = default;
        return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out value) && value.ValueKind == kind;
    }

    /// <summary>The address when it is a web address (http or https), otherwise null, so no record carries a link of another kind.</summary>
    public static string? Web(string? address) => PrismaReviewEngine.IsWebAddress(address) ? address : null;
}
