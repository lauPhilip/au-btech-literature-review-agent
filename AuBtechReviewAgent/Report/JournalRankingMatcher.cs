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
// about 11 MB, so each year is read once into a title-to-quartile dictionary and reused by every run. A year outside
// the data uses the nearest file, and an unknown year (0) the newest. Titles match exactly after normalising (lower
// case, "&" as "and", punctuation stripped, spaces collapsed), never by "contains", which matched short titles such as
// "Nature" inside unrelated venue names; the first, highest-ranked row wins. No match is "N/A".
public static class JournalRankingMatcher
{
    private static readonly ConcurrentDictionary<int, Lazy<IReadOnlyDictionary<string, string>>> Cache = new();

    public static string LookupQuartile(string journalName, int year)
    {
        if (string.IsNullOrWhiteSpace(journalName)) return "N/A";

        int targetYear = year <= 0 ? 2025 : Math.Clamp(year, 2020, 2025);
        string wanted = Normalize(journalName);
        if (wanted.Length == 0) return "N/A";

        var table = Cache.GetOrAdd(targetYear, y => new Lazy<IReadOnlyDictionary<string, string>>(() => LoadYear(y))).Value;
        return table.TryGetValue(wanted, out var quartile) ? quartile : "N/A";
    }

    private static IReadOnlyDictionary<string, string> LoadYear(int year)
    {
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        string? csvPath = FindDatasetPath(year);
        if (csvPath == null) return table;

        try
        {
            using var reader = new StreamReader(csvPath);
            string headerLine = reader.ReadLine() ?? "";
            var headers = headerLine.Split(';').Select(h => h.Trim('"')).ToList();

            int titleIdx = headers.FindIndex(h => h.Equals("Title", StringComparison.OrdinalIgnoreCase));
            int quartileIdx = headers.FindIndex(h => h.Contains("Quartile", StringComparison.OrdinalIgnoreCase));
            if (titleIdx == -1 || quartileIdx == -1) return table;

            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                var tokens = line.Split(';');
                if (tokens.Length <= Math.Max(titleIdx, quartileIdx)) continue;

                string quartileValue = tokens[quartileIdx].Trim('"');
                if (!Regex.IsMatch(quartileValue, "^Q[1-4]$")) continue;
                table.TryAdd(Normalize(tokens[titleIdx]), quartileValue);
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
        return Regex.Replace(v, @"\s+", " ").Trim();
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
