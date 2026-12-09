using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// web-themes.json, the themes of a lean grey literature review (docs/roadmap/grey-review.md, step W-4). Each theme has
// a short name from the model and the ids of the findings it holds (F1, F2 and so on, from web-findings.json); the
// number of pages behind a theme is counted in code from those ids. Findings the model placed in no theme are listed in
// Unplaced by code, so every kept finding is either in one theme or named there. With no findings the model is not asked
// and the file has no themes.
public sealed class WebTheme
{
    public string Name { get; set; } = "";
    public List<string> Findings { get; set; } = new();
    public int Pages { get; set; }
}

public sealed class WebThemesFile
{
    public Guid RunId { get; set; }
    public DateTime ThemedUtc { get; set; }
    public string PromptVersion { get; set; } = WebThemer.PromptVersion;
    public string Model { get; set; } = "";
    public List<WebTheme> Themes { get; set; } = new();
    public List<string> Unplaced { get; set; } = new();

    public int Placed => Themes.Sum(t => t.Findings.Count);
}
