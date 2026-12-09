using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// web-findings.json, what each read page of a lean grey literature review says about the question
// (docs/roadmap/grey-review.md, step W-4). Every page that was read has one entry, in the order of web-pages.json: the
// SHA-256 of the snapshot the findings were taken from, what part of it the model was given (null when the whole page),
// the findings that kept their quote and the ones that did not, or why the page gave none. A finding is one sentence in
// the model's words with a verbatim quote from the page; code numbers the kept findings F1, F2 and so on across the run,
// in page order, so the themes and the report can name them. A rejected finding keeps its text, its quote and the reason
// code gave, so the count of rejected findings in the method can be checked against this file.
public sealed class WebFinding
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    public string Quote { get; set; } = "";
}

public sealed class WebRejectedFinding
{
    public string Text { get; set; } = "";
    public string Quote { get; set; } = "";
    public string Reason { get; set; } = "";
}

public sealed class WebPageFindings
{
    public string Url { get; set; } = "";
    public string TextSha256 { get; set; } = "";
    public string? Passages { get; set; }
    public List<WebFinding> Findings { get; set; } = new();
    public List<WebRejectedFinding> Rejected { get; set; } = new();
    public string? Error { get; set; }
}

public sealed class WebFindingsFile
{
    public Guid RunId { get; set; }
    public DateTime FoundUtc { get; set; }
    public string PromptVersion { get; set; } = WebFinder.PromptVersion;
    public string Model { get; set; } = "";
    public List<WebPageFindings> Pages { get; set; } = new();

    public IEnumerable<WebFinding> All => Pages.SelectMany(p => p.Findings);

    public int Kept => Pages.Sum(p => p.Findings.Count);

    public int RejectedCount => Pages.Sum(p => p.Rejected.Count);

    public WebPageFindings? PageOf(string findingId) => Pages.FirstOrDefault(p => p.Findings.Any(f => f.Id == findingId));
}
