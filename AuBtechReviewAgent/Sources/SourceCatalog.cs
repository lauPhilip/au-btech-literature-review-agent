using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The fixed list of sources a user can tick on the dashboard, and which key each one needs.
// The Key is stored in the run ledger (ReviewState.SelectedSources); DisplayName is what the report prints. The open
// databases (OpenAlex, Semantic Scholar, Crossref) are free, need no key and allow this use; they replaced the Google
// Scholar and ResearchGate route through SerpApi. appsettings.json ships with "YOUR_..._PLACEHOLDER" values, which once
// counted as real keys and made every run log a failed search, so IsUsableKey refuses them.
public enum SourceKeyKind { None, Elsevier, Ieee }

public record SourceOption(string Key, string DisplayName, SourceKeyKind KeyKind, string KeyLabel);

public static class SourceCatalog
{
    public static readonly IReadOnlyList<SourceOption> All = new List<SourceOption>
    {
        new("arxiv",        "arXiv",                     SourceKeyKind.None,     ""),
        new("scopus",       "Scopus / ScienceDirect",    SourceKeyKind.Elsevier, "Elsevier key"),
        new("ieee",         "IEEE Xplore",               SourceKeyKind.Ieee,     "IEEE key"),
        new("openalex",        "OpenAlex",         SourceKeyKind.None, ""),
        new("semanticscholar", "Semantic Scholar", SourceKeyKind.None, ""),
        new("crossref",        "Crossref",         SourceKeyKind.None, ""),
    };

    public static IReadOnlyList<string> AllKeys => All.Select(s => s.Key).ToList();

    public static SourceOption? Find(string key) =>
        All.FirstOrDefault(s => s.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    public static string DisplayNameFor(string key) => Find(key)?.DisplayName ?? key;

    public static bool IsUsableKey(string? key) =>
        !string.IsNullOrWhiteSpace(key)
        && !key.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase)
        && !key.Contains("PLACEHOLDER", StringComparison.OrdinalIgnoreCase);
}
