using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// web-search.json, what the search and screening step of a lean grey literature review did (docs/roadmap/grey-review.md,
// step W-3). Tavily's terms forbid keeping its answers, so nothing here comes from them but the address of each hit:
// each search keeps its string, when it ran, how many hits came back and were new, and the file and SHA-256 of the
// note written in code in place of the raw answer (TavilySource.Kept); each hit keeps its address, the searches that
// found it (by their number), a kind read from the address in code (TavilySource.KindOf), and the screening decision
// with the model's reason in its own words. Titles and snippets are used to screen and are never written here. The
// screening prompt's version and model are on file, so a reader knows which rule made the decisions.
public sealed class WebSearchLog
{
    public int Number { get; set; }
    public string SearchString { get; set; } = "";
    public DateTime SearchedUtc { get; set; }
    public int Returned { get; set; }
    public int New { get; set; }
    public string NoteFile { get; set; } = "";
    public string NoteSha256 { get; set; } = "";
    public string? Error { get; set; }
}

public sealed class WebHit
{
    public const string Included = "Included";
    public const string Excluded = "Excluded";
    public const string NotScreened = "Not screened";

    public string Url { get; set; } = "";
    public string Kind { get; set; } = "";
    public List<int> FoundBy { get; set; } = new();
    public string Decision { get; set; } = NotScreened;
    public string Reason { get; set; } = "";
}

public sealed class WebSearchFile
{
    public Guid RunId { get; set; }
    public DateTime SearchedUtc { get; set; }
    public string Engine { get; set; } = "Tavily search API (basic depth)";
    public string KeptNote { get; set; } = "Tavily's terms forbid keeping its answers; only the addresses of its hits are kept.";
    public int Credits { get; set; }
    public string ScreeningVersion { get; set; } = WebScreener.PromptVersion;
    public string ScreeningModel { get; set; } = "";
    public List<WebSearchLog> Searches { get; set; } = new();
    public List<WebHit> Hits { get; set; } = new();

    public int Count(string decision) => Hits.Count(h => h.Decision == decision);
}
