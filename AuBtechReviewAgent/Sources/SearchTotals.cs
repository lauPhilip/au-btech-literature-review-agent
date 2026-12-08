using System;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// How many records matched a search in the database, read from the database's own first answer (issue #1027). The run
// keeps only the records it takes, up to its cap, so without this a reader cannot tell whether 20 records were 20 of 25
// or 20 of 12,000. Each source states the total in its own field: OpenAlex meta.count, arXiv's Atom feed and Scopus
// opensearch:totalResults, IEEE Xplore total_records, Crossref message.total-results and Semantic Scholar total. A pure
// function of the raw answer, so a saved answer reads the same again; an answer without a total (or one that cannot be
// read) gives none, and nothing is guessed.
public static class SearchTotals
{
    private static readonly Regex AtomTotal = new(@"<(?:opensearch:)?totalResults[^>]*>\s*(\d+)\s*<", RegexOptions.Compiled);

    public static int? From(string? raw)
    {
        string text = raw?.TrimStart() ?? "";
        if (text.Length == 0) return null;
        if (text.StartsWith('<'))
            return AtomTotal.Match(text) is { Success: true } m && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int atom) ? atom : null;
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            return Number(root, "meta", "count") ?? Number(root, "search-results", "opensearch:totalResults") ?? Number(root, "total_records")
                ?? Number(root, "message", "total-results") ?? Number(root, "total");
        }
        catch (JsonException) { return null; }
    }

    private static int? Number(JsonElement root, params string[] path)
    {
        var at = root;
        foreach (string name in path)
            if (at.ValueKind != JsonValueKind.Object || !at.TryGetProperty(name, out at)) return null;
        if (at.ValueKind == JsonValueKind.Number && at.TryGetInt64(out long n)) return n is >= 0 and <= int.MaxValue ? (int)n : null;
        if (at.ValueKind == JsonValueKind.String && int.TryParse(at.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out int s)) return s;
        return null;
    }
}
