using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// web-report.json, the short report of a lean grey literature review (docs/roadmap/grey-review.md, step W-5). The
// sources are the read pages behind the themes, numbered in code in the order of web-pages.json, so a citation [2]
// points at source 2; each keeps its address, the page's own title, its site, the kind read from its address, when it
// was read, its Wayback Machine address, the SHA-256 of its snapshot and the findings it gave. The model wrote the
// short answer and one paragraph per theme from the findings; the text here is the text after the citation check and
// its repair (web-citation-audit.json holds every verdict). The counts of the check are kept as CitationCheckSteps, so
// the method can say what happened in each step and a reader can check it against the audit.
public sealed class WebReportSource
{
    public int Number { get; set; }
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string Site { get; set; } = "";
    public string Kind { get; set; } = "";
    public DateTime AccessedUtc { get; set; }
    public string WaybackUrl { get; set; } = "";
    public string TextSha256 { get; set; } = "";
    public List<string> Findings { get; set; } = new();
}

public sealed class WebReportSection
{
    public string Theme { get; set; } = "";
    public string Field { get; set; } = "";
    public string Text { get; set; } = "";
}

public sealed class WebReportFile
{
    public const string AnswerField = "answer";

    public Guid RunId { get; set; }
    public DateTime WrittenUtc { get; set; }
    public string PromptVersion { get; set; } = WebReportWriter.PromptVersion;
    public string Model { get; set; } = "";
    public string Answer { get; set; } = "";
    public List<WebReportSection> Sections { get; set; } = new();
    public List<WebReportSource> Sources { get; set; } = new();
    public CitationSupportSummary? Checks { get; set; }
    public CitationCheckSteps? Steps { get; set; }

    public static string ThemeField(int index) => $"theme-{index + 1}";

    public IEnumerable<(string Field, string Text)> Fields() =>
        new[] { (AnswerField, Answer) }.Concat(Sections.Select(s => (s.Field, s.Text)));

    public WebReportSource? Source(int number) => Sources.FirstOrDefault(s => s.Number == number);

    public string Label(WebReportSource source) =>
        $"{WebReportText.KindLabel(source.Kind)}, read {source.AccessedUtc:yyyy-MM-dd}";
}
