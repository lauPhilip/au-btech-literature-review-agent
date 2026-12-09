using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The report step of a lean grey literature review (docs/roadmap/grey-review.md, step W-5, decision 0026): the model
// writes a short answer to the question and one paragraph per theme, from the kept findings only, citing the pages by
// number; then every citation is checked against the snapshot of the page it cites and repaired with the shared
// grounding service (WebReportWriter.Check.cs). Sources are numbered in code: the read pages behind the themes, in the
// order of web-pages.json. The findings and their quotes go to the model as data (PromptSafety.Wrap). The answer is JSON
// checked in code: one paragraph per theme, in the themes' order and under their names; each text of a set length with
// at least one citation, citing only the pages behind its own theme (the short answer may cite any source), at most
// ReviewWriter.MaxReferencesPerSentence references a sentence, and no phrase aimed at the model (a strong PromptSafety
// hit). The method, the counts and the references are written in code (WebReportText, GreyReferences). The run goes
// from "Themed" through "Writing" to "Reported", and back to "Themed" when the step fails. Raise PromptVersion when the
// prompt changes.
public sealed partial class WebReportWriter
{
    public const string ReportFile = "web-report.json";
    public const string AuditFile = "web-citation-audit.json";
    public const string StageWriting = "Writing";
    public const string StageReported = "Reported";
    public const string PromptVersion = "web-report-v1";
    public const string Review = "grey literature review";
    public const int MinText = 40;
    public const int MaxAnswer = 800;
    public const int MaxParagraph = 1600;
    public const int Parallel = 4;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly RunStore _runs;
    private readonly WebReviewPlanner _planner;
    private readonly WebPageReader _reader;
    private readonly WebFinder _finder;
    private readonly WebThemer _themer;
    private readonly Func<IChatCompletionService> _chat;
    private readonly string _model;

    public WebReportWriter(RunStore runs, WebReviewPlanner planner, WebPageReader reader, WebFinder finder, WebThemer themer, Func<IChatCompletionService> chat, string model = "")
    {
        _runs = runs;
        _planner = planner;
        _reader = reader;
        _finder = finder;
        _themer = themer;
        _chat = chat;
        _model = model;
    }

    public sealed class Answer
    {
        public string? Summary { get; set; }
        public List<Paragraph> Themes { get; set; } = new();
    }

    public sealed class Paragraph
    {
        public string? Theme { get; set; }
        public string? Text { get; set; }
    }

    public WebReportFile? Load(Guid runId) => Read<WebReportFile>(runId, ReportFile);

    public MultivocalCitationAudit? LoadAudit(Guid runId) => Read<MultivocalCitationAudit>(runId, AuditFile);

    private T? Read<T>(Guid runId, string name) where T : class
    {
        string path = Path.Join(_runs.FolderOf(runId), name);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json); }
        catch (JsonException) { return null; }
    }

    public static List<WebReportSource> Sources(WebPagesFile pages, WebSearchFile? search, WebFindingsFile findings, WebThemesFile themes)
    {
        var placed = themes.Themes.SelectMany(t => t.Findings).ToHashSet(StringComparer.Ordinal);
        var sources = new List<WebReportSource>();
        foreach (var page in pages.Pages.Where(p => p.NotKept == null))
        {
            var ids = findings.Pages.FirstOrDefault(f => f.Url == page.Url)?.Findings.Select(f => f.Id).Where(placed.Contains).ToList() ?? new();
            if (ids.Count == 0) continue;
            sources.Add(new WebReportSource
            {
                Number = sources.Count + 1,
                Url = WebAddress.IsHttp(page.Url) ? page.Url : "",
                Title = ReviewInputGuard.Normalize(page.Title, singleLine: true).Trim(),
                Site = SiteOf(page.Url),
                Kind = search?.Hits.FirstOrDefault(h => h.Url == page.Url)?.Kind ?? "",
                AccessedUtc = page.AccessedUtc,
                WaybackUrl = WebAddress.IsHttp(page.WaybackUrl) ? page.WaybackUrl : "",
                TextSha256 = page.TextSha256,
                Findings = ids,
            });
        }
        return sources;
    }

    public static string SiteOf(string url)
    {
        string host = GreySourceHttp.HostOf(url);
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }

    public static IReadOnlyList<int> AllowedFor(WebTheme theme, IReadOnlyList<WebReportSource> sources) =>
        sources.Where(s => s.Findings.Any(theme.Findings.Contains)).Select(s => s.Number).ToList();

    public static string Prompt(string question, WebFindingsFile findings, WebThemesFile themes, IReadOnlyList<WebReportSource> sources)
    {
        var data = new StringBuilder();
        var byId = findings.All.ToDictionary(f => f.Id, StringComparer.Ordinal);
        for (int i = 0; i < themes.Themes.Count; i++)
        {
            var theme = themes.Themes[i];
            data.AppendLine($"THEME {i + 1}: {theme.Name}");
            foreach (var id in theme.Findings)
            {
                var source = sources.FirstOrDefault(s => s.Findings.Contains(id));
                if (source == null || !byId.TryGetValue(id, out var finding)) continue;
                data.AppendLine($"[{source.Number}] ({source.Site}, {WebReportText.KindLabel(source.Kind)}) {finding.Text} Quote: \"{finding.Quote}\"");
            }
            data.AppendLine();
        }
        return $$"""
            You write the short report of a review of what the web says about one question, from findings that were taken from web pages and checked.

            {{PromptSafety.DataOnlyNotice}}

            THE QUESTION:
            {{PromptSafety.Wrap(question, "the reviewer's question")}}

            THE THEMES, each with its findings; [n] is the number of the page a finding comes from:
            {{PromptSafety.Wrap(data.ToString(), "findings from web pages")}}

            Write one paragraph for each theme, in the order given and under its name, of two to five sentences. Say only what the pages say, and say whose view it is where the kind of page matters ("one vendor's documentation says"). Cite the page after each claim as [n], using only the numbers listed under that theme. Do not add what you know yourself, and do not describe how the review was done.
            Then write a summary of two or three sentences that answers the question across the themes, with citations.
            A sentence cites at most {{ReviewWriter.MaxReferencesPerSentence}} pages in all its markers together, and ideally one or two. Write plain sentences, with no headings, lists or Markdown.

            Respond ONLY with a valid minified JSON object: {"summary":"two or three sentences","themes":[{"theme":"the theme's name","text":"the paragraph"}]}
            """;
    }

    public static string? Problem(Answer answer, WebThemesFile themes, IReadOnlyList<WebReportSource> sources)
    {
        if (answer.Themes.Count != themes.Themes.Count) return $"write exactly {themes.Themes.Count} paragraphs, one per theme.";
        var all = sources.Select(s => s.Number).ToHashSet();
        string? problem = TextProblem("the summary", answer.Summary, MaxAnswer, all);
        if (problem != null) return problem;
        for (int i = 0; i < themes.Themes.Count; i++)
        {
            var theme = themes.Themes[i];
            if (!string.Equals(answer.Themes[i].Theme?.Trim(), theme.Name, StringComparison.OrdinalIgnoreCase))
                return $"paragraph {i + 1} must be about the theme \"{theme.Name}\", in the order given.";
            problem = TextProblem($"the paragraph on \"{theme.Name}\"", answer.Themes[i].Text, MaxParagraph, AllowedFor(theme, sources).ToHashSet());
            if (problem != null) return problem;
        }
        return null;
    }

    private static string? TextProblem(string part, string? text, int max, HashSet<int> allowed)
    {
        string body = text?.Trim() ?? "";
        if (body.Length < MinText || body.Length > max) return $"{part} must be {MinText} to {max} characters.";
        if (PromptSafety.AnyStrong(PromptSafety.Find(body))) return $"{part} must only say what the pages say.";
        var cited = ThematicSynthesis.CitedIn(body);
        if (cited.Count == 0) return $"{part} needs citations such as [1].";
        var wrong = cited.Where(n => !allowed.Contains(n)).ToList();
        if (wrong.Count > 0) return $"{part} cites [{string.Join("], [", wrong)}]; cite only {(allowed.Count == 0 ? "no pages" : "[" + string.Join("], [", allowed.OrderBy(n => n)) + "]")}.";
        return ReviewWriter.CitationLoadProblem(body, part: part);
    }
}
