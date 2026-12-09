using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The themes step of a lean grey literature review (docs/roadmap/grey-review.md, step W-4): the model groups the kept
// findings into at most MaxThemes themes and names each one. It is given the question and each finding with its id and
// the page's address, as data; the quotes stay on file. The answer is JSON checked in code: one to MaxThemes themes,
// each with a distinct name of MinName to MaxName characters and no phrase aimed at the model (a strong PromptSafety
// hit; "System prompt design" is a fair name), and at least one finding;
// every id must be a kept finding and may sit in one theme only. Findings in no theme are listed by code. The number of
// pages behind each theme is counted in code. With no kept findings the model is not asked. The run goes from "Found"
// through "Theming" to "Themed", and back to "Found" when the step fails. Raise PromptVersion when the prompt changes.
public sealed class WebThemer
{
    public const string ThemesFile = "web-themes.json";
    public const string StageTheming = "Theming";
    public const string StageThemed = "Themed";
    public const string PromptVersion = "web-themes-v1";
    public const int MaxThemes = 5;
    public const int MinName = 3;
    public const int MaxName = 80;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly RunStore _runs;
    private readonly WebReviewPlanner _planner;
    private readonly WebFinder _finder;
    private readonly Func<IChatCompletionService> _chat;
    private readonly string _model;

    public WebThemer(RunStore runs, WebReviewPlanner planner, WebFinder finder, Func<IChatCompletionService> chat, string model = "")
    {
        _runs = runs;
        _planner = planner;
        _finder = finder;
        _chat = chat;
        _model = model;
    }

    public sealed class Answer
    {
        public List<Item> Themes { get; set; } = new();
    }

    public sealed class Item
    {
        public string? Name { get; set; }
        public List<string> Findings { get; set; } = new();
    }

    public WebThemesFile? Load(Guid runId)
    {
        string path = Path.Join(_runs.FolderOf(runId), ThemesFile);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<WebThemesFile>(File.ReadAllText(path), Json); }
        catch (JsonException) { return null; }
    }

    public async Task<WebThemesFile> ThemeAsync(Guid runId, string? editKey, IProgress<string>? progress = null)
    {
        if (!_runs.CanEdit(runId, editKey)) throw new InvalidOperationException("Only the browser that planned this run can group its findings.");
        var planned = _planner.Load(runId) ?? throw new InvalidOperationException("This run has no web review plan.");
        var header = _runs.LoadHeader(runId) ?? throw new InvalidOperationException("This run could not be found.");
        if (header.Stage is not (WebFinder.StageFound or StageTheming)) throw new InvalidOperationException("This run is not ready for its themes.");
        var findings = _finder.Load(runId) ?? throw new InvalidOperationException("This run has no findings on file.");
        string folder = _runs.FolderOf(runId);
        await RunHeader.WriteAsync(folder, header with { Stage = StageTheming });
        try
        {
            progress?.Report($"Grouping {findings.Kept} findings into themes");
            var file = new WebThemesFile { RunId = runId, ThemedUtc = DateTime.UtcNow, Model = _model };
            if (findings.Kept > 0)
            {
                Answer answer;
                using (LlmStage.Begin("synthesis"))
                    answer = await LlmJson.GetAsync<Answer>(_chat(), Prompt(planned.Plan.Question, findings), LlmJson.JsonMode(0), a => Problem(a, findings));
                Fill(file, answer, findings);
            }
            await SafeFile.WriteAllTextAsync(Path.Join(folder, ThemesFile), JsonSerializer.Serialize(file, Json));
            await RunHeader.WriteAsync(folder, header with { Stage = StageThemed });
            return file;
        }
        catch
        {
            await RunHeader.WriteAsync(folder, header with { Stage = WebFinder.StageFound });
            throw;
        }
    }

    public static string Prompt(string question, WebFindingsFile findings)
    {
        var list = new StringBuilder();
        foreach (var page in findings.Pages)
            foreach (var finding in page.Findings)
                list.AppendLine($"{finding.Id} ({page.Url}): {finding.Text}");
        return $$"""
            You group the findings of a review of what the web says about one question into themes.

            {{PromptSafety.DataOnlyNotice}}

            THE QUESTION:
            {{PromptSafety.Wrap(question, "the reviewer's question")}}

            THE FINDINGS, each with its id and the page it comes from:
            {{PromptSafety.Wrap(list.ToString(), "findings from web pages")}}

            Make at most {{MaxThemes}} themes that together answer the question. Give each theme a short plain name of a few words that says what its findings have in common. Put each finding in at most one theme, by its id. Leave out a finding that fits no theme. Use only the ids listed.

            Respond ONLY with a valid minified JSON object: {"themes":[{"name":"short name","findings":["F1","F2"]}]}
            """;
    }

    public static string? Problem(Answer answer, WebFindingsFile findings)
    {
        if (answer.Themes.Count is 0 or > MaxThemes) return $"give one to {MaxThemes} themes.";
        var known = findings.All.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var theme in answer.Themes)
        {
            string name = theme.Name?.Trim() ?? "";
            if (name.Length < MinName || name.Length > MaxName) return $"every theme needs a name of {MinName} to {MaxName} characters.";
            if (!names.Add(name)) return $"two themes are both called \"{name}\".";
            if (PromptSafety.AnyStrong(PromptSafety.Find(name))) return "a theme's name must only say what its findings share.";
            if (theme.Findings.Count == 0) return $"the theme \"{name}\" has no findings.";
            foreach (var id in theme.Findings.Select(i => i?.Trim() ?? ""))
            {
                if (!known.Contains(id)) return $"\"{id}\" is not the id of a finding.";
                if (!used.Add(id)) return $"{id} is in more than one theme.";
            }
        }
        return null;
    }

    public static void Fill(WebThemesFile file, Answer answer, WebFindingsFile findings)
    {
        foreach (var item in answer.Themes)
        {
            var ids = item.Findings.Select(i => i.Trim()).ToList();
            file.Themes.Add(new WebTheme
            {
                Name = ReviewInputGuard.Normalize(item.Name, singleLine: true).Trim(),
                Findings = ids,
                Pages = ids.Select(id => findings.PageOf(id)?.Url).Distinct().Count(),
            });
        }
        var placed = file.Themes.SelectMany(t => t.Findings).ToHashSet(StringComparer.Ordinal);
        file.Unplaced = findings.All.Select(f => f.Id).Where(id => !placed.Contains(id)).ToList();
    }
}
