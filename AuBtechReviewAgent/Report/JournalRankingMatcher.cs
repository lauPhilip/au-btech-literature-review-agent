using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Linq;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The SJR best quartile of a journal from the yearly Scimago files shipped as "ScimagoData/scimagojr <year>.csv" (the
// older name "scimago_<year>.csv" is accepted too: asking only for it once made every quartile silently N/A). The files
// are looked for next to the binaries and in the content root, which dotnet run and dotnet watch use. Each file is
// about 11 MB, so each year is read once into a title index and an ISSN index and reused by every run. A year outside
// the data uses the nearest file, and an unknown year (0) the newest. A record with an ISSN (from the reference
// enrichment) is matched by it first, since two journals can share a name: MDPI's "Applied Sciences" is "Applied
// Sciences (Switzerland)" in SJR, and another journal is "Applied Sciences" (#1142). Titles match exactly after
// normalising (lower case, "&" as "and", punctuation stripped, spaces collapsed, a leading "The" dropped), never by
// "contains", which matched short titles such as "Nature" inside unrelated venue names; the first, highest-ranked row
// wins, and a title whose row has other ISSNs than the record's is not a match. No match is "N/A".
public static class JournalRankingMatcher
{
    private sealed record Row(string Quartile, IReadOnlyList<string> Issns);

    private sealed record YearTable(Dictionary<string, Row> ByTitle, Dictionary<string, string> ByIssn);

    private static readonly ConcurrentDictionary<int, Lazy<YearTable>> Cache = new();

    public static string LookupQuartile(string journalName, int year, IReadOnlyList<string>? issns = null)
    {
        int targetYear = year <= 0 ? 2025 : Math.Clamp(year, 2020, 2025);
        var own = (issns ?? Array.Empty<string>()).Select(ReferenceDetails.Issn).OfType<string>().ToList();
        if (string.IsNullOrWhiteSpace(journalName) && own.Count == 0) return "N/A";

        var table = Cache.GetOrAdd(targetYear, y => new Lazy<YearTable>(() => LoadYear(y))).Value;
        foreach (string issn in own)
            if (table.ByIssn.TryGetValue(issn, out var byIssn)) return byIssn;

        string wanted = Normalize(journalName);
        if (wanted.Length == 0 || !table.ByTitle.TryGetValue(wanted, out var row)) return "N/A";
        return own.Count > 0 && row.Issns.Count > 0 && !row.Issns.Intersect(own).Any() ? "N/A" : row.Quartile;
    }

    private static YearTable LoadYear(int year)
    {
        var table = new YearTable(new Dictionary<string, Row>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal));
        string? csvPath = FindDatasetPath(year);
        if (csvPath == null) return table;

        try
        {
            using var reader = new StreamReader(csvPath);
            string headerLine = reader.ReadLine() ?? "";
            var headers = headerLine.Split(';').Select(h => h.Trim('"')).ToList();

            int titleIdx = headers.FindIndex(h => h.Equals("Title", StringComparison.OrdinalIgnoreCase));
            int quartileIdx = headers.FindIndex(h => h.Contains("Quartile", StringComparison.OrdinalIgnoreCase));
            int issnIdx = headers.FindIndex(h => h.Equals("Issn", StringComparison.OrdinalIgnoreCase));
            if (titleIdx == -1 || quartileIdx == -1) return table;

            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                var tokens = line.Split(';');
                if (tokens.Length <= Math.Max(titleIdx, quartileIdx)) continue;

                string quartileValue = tokens[quartileIdx].Trim('"');
                if (!Regex.IsMatch(quartileValue, "^Q[1-4]$")) continue;
                var rowIssns = issnIdx >= 0 && tokens.Length > issnIdx
                    ? tokens[issnIdx].Trim('"').Split(',').Select(ReferenceDetails.Issn).OfType<string>().ToList()
                    : new List<string>();
                table.ByTitle.TryAdd(Normalize(tokens[titleIdx]), new Row(quartileValue, rowIssns));
                foreach (string issn in rowIssns) table.ByIssn.TryAdd(issn, quartileValue);
            }
        }
        catch (Exception ex)
        {
            AppLog.For("Scimago").LogWarning("Could not read {Path}: {Message}", csvPath, ex.Message);
        }
        return table;
    }

    public static string Normalize(string? venue)
    {
        string v = (venue ?? "").Trim('"').ToLowerInvariant().Replace("&", " and ");
        v = Regex.Replace(v, @"[^\p{L}\p{N}]+", " ");
        v = Regex.Replace(v, @"\s+", " ").Trim();
        return v.StartsWith("the ", StringComparison.Ordinal) ? v[4..] : v;
    }

    private static string? FindDatasetPath(int year)
    {
        var roots = new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() }.Distinct();
        var names = new[] { $"scimagojr {year}.csv", $"scimago_{year}.csv" };
        foreach (var root in roots)
            foreach (var name in names)
            {
                string path = Path.Join(root, "ScimagoData", name);
                if (File.Exists(path)) return path;
            }
        return null;
    }
}
