using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The three questions put to the model for each research question and the answers they must give, each checked in code.
// Step 1 names and describes the themes of a question from its value groups (the findings with the same attribute and
// value, grouped in code); one to six themes, each named once. Step 2 places one batch of value groups in the themes:
// every group of the batch once, in named themes only, or in none with a reason. Step 3 names the tensions in one
// theme, between values of different sources, from sample quotes. How many sources say something ("the majority of
// sources", "most practitioners", "12 sources") is counted in code, never by the model, so no description may count
// sources.
//
// With formal findings (block I-5) each value says which pools its sources are in (", 1 academic, 2 grey"), so a
// disagreement between the state of the art and the state of the practice can be named; a grey literature review's
// prompt is unchanged. Each tension names two values and says how they disagree in one short sentence, since it goes
// into the report. A tension that names a value outside the theme, or whose two values come from the same single
// source, is left out with a note. The tension rests on the two findings the model names when each is one of the
// example quotes it was shown for its value (ValueGroup.Samples) and the two come from different sources; the pool
// label is decided from them. Without such a pair the tension stays between the values, with no citation and no pool
// label, since code may not pick two findings that do not disagree and call it a tension between the art and the
// practice (issue #463). The model sees the values by id; the reader sees their names.
public sealed partial class MultivocalSynthesiser
{
    public static async Task<ModelThemeList> AskThemesAsync(IChatCompletionService chat, string topic, string question, string questionText, IReadOnlyList<ValueGroup> groups)
    {
        string list = string.Join("\n", groups.Select(g => $"{g.Attribute}: {g.Value} ({g.Sources} source{(g.Sources == 1 ? "" : "s")})"));
        var prompt = $$"""
            You synthesise the findings of a multivocal literature review for one research question (Garousi et al. 2019, G13), by qualitative coding.
            Topic: {{PromptSafety.Wrap(topic, "review topic")}}
            Research question {{question}}: {{PromptSafety.Wrap(questionText, "research question")}}

            {{PromptSafety.ReviewerInputNotice}}
            {{PromptSafety.DataOnlyNotice}}

            WHAT THE SOURCES SAY (attribute: value, and how many sources say it):
            {{PromptSafety.Wrap(list, "values")}}

            Name one to {{MaxThemesPerQuestion}} themes that together answer the question from these values. Name each theme in a few plain words and describe in one sentence what it covers. Do not say how many sources support a theme, or whether it is true: that is counted and judged separately.

            Respond ONLY with a valid minified JSON object of this shape:
            {"themes":[{"name":"Theme name","description":"One sentence."}]}
            """;
        return await LlmJson.GetAsync<ModelThemeList>(chat, prompt, LlmJson.JsonMode(0.2), ModelThemeList.Problem, repairAttempts: 2);
    }

    public static async Task<ModelPlacement> AskPlacementAsync(IChatCompletionService chat, string question, string questionText, ModelThemeList themes, IReadOnlyList<ValueGroup> batch)
    {
        string themeList = string.Join("\n", themes.Themes.Select(t => $"- {t.Name.Trim()}: {t.Description.Trim()}"));
        string list = string.Join("\n", batch.Select(g => $"{g.Id} {g.Attribute}: {g.Value} ({g.Sources} source{(g.Sources == 1 ? "" : "s")}); for example {string.Join(" / ", g.Samples)}"));
        var prompt = $$"""
            You place the findings of a multivocal literature review in its themes, for research question {{question}}: {{PromptSafety.Wrap(questionText, "research question")}}

            THEMES:
            {{PromptSafety.Wrap(themeList, "themes")}}

            {{PromptSafety.ReviewerInputNotice}}
            {{PromptSafety.DataOnlyNotice}}

            VALUES TO PLACE (id, attribute: value, sources, example quotes):
            {{PromptSafety.Wrap(list, "values")}}

            Place every value above: give the names of the themes it belongs to (one or more, written exactly as above), or no theme with the reason it fits none.

            Respond ONLY with a valid minified JSON object of this shape, one entry per value:
            {"placements":[{"group":"V1","themes":["Theme name"],"reason":""},{"group":"V2","themes":[],"reason":"Why it fits no theme."}]}
            """;
        var ids = batch.Select(g => g.Id).ToHashSet();
        var names = themes.Themes.Select(t => t.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return await LlmJson.GetAsync<ModelPlacement>(chat, prompt, LlmJson.JsonMode(0.0), a => ModelPlacement.Problem(a, ids, names), repairAttempts: 2);
    }

    public static async Task<ModelTensions> AskTensionsAsync(IChatCompletionService chat, string question, string questionText, string theme,
        IReadOnlyList<ValueGroup> groups, IReadOnlyList<SynthesisFinding> findings)
    {
        bool pools = findings.Any(f => f.Literature == "formal");
        string list = string.Join("\n", groups.Select(g => $"{g.Id} {g.Attribute}: {g.Value} ({g.Sources} source{(g.Sources == 1 ? "" : "s")}{(pools ? PoolsOf(g, findings) : "")}); for example {string.Join(" / ", g.Samples)}"));
        string poolNote = pools
            ? " Academic sources show the state of the art and grey sources the state of the practice; where they disagree, name it, as it matters most."
            : "";
        var prompt = $$"""
            In a multivocal literature review, research question {{question}}: {{PromptSafety.Wrap(questionText, "research question")}}
            Theme: {{PromptSafety.Wrap(theme, "theme")}}

            {{PromptSafety.ReviewerInputNotice}}
            {{PromptSafety.DataOnlyNotice}}

            VALUES IN THIS THEME (id, attribute: value, sources, example quotes with their finding ids):
            {{PromptSafety.Wrap(list, "values")}}

            Name the tensions: pairs of values whose sources disagree or contradict each other about how to do something or what works, with one sentence on how, using the values' names, not their ids. Values that are merely different, or different options, are not tensions. Only real disagreements; none is fine.{{poolNote}}
            For each tension also give "findingA" and "findingB": the finding ids (such as F1.3) of one example quote of each value, where the two quotes themselves disagree. Leave both empty when no two of the example quotes disagree directly; the tension is then shown between the values, citing no source.

            Respond ONLY with a valid minified JSON object of this shape:
            {"tensions":[{"groupA":"V1","groupB":"V4","findingA":"F1.3","findingB":"F4.2","description":"One sentence."}]}
            """;
        return await LlmJson.GetAsync<ModelTensions>(chat, prompt, LlmJson.JsonMode(0.2), ModelTensions.Problem);
    }

    private static string PoolsOf(ValueGroup group, IReadOnlyList<SynthesisFinding> findings)
    {
        var sources = findings.Where(f => group.Findings.Contains(f.Id)).GroupBy(f => f.Address).Select(g => g.First().Literature).ToList();
        return $", {sources.Count(l => l == "formal")} academic, {sources.Count(l => l == "grey")} grey";
    }

    public static List<SynthesisTension> TensionsFor(ModelTensions answer, IReadOnlyList<ValueGroup> groups, IReadOnlyList<SynthesisFinding> findings, out List<string> notes)
    {
        notes = new List<string>();
        var byId = groups.ToDictionary(g => g.Id);
        var byFinding = findings.ToDictionary(f => f.Id);
        var tensions = new List<SynthesisTension>();
        int outside = 0, oneSource = 0, unchecked_ = 0;
        foreach (var t in answer.Tensions)
        {
            if (!byId.TryGetValue(t.GroupA.Trim(), out var a) || !byId.TryGetValue(t.GroupB.Trim(), out var b) || a == b)
            {
                outside++;
                continue;
            }
            if (!a.Findings.Any(fa => b.Findings.Any(fb => byFinding[fa].Address != byFinding[fb].Address)))
            {
                oneSource++;
                continue;
            }
            var named = NamedPair(t, a, b, byFinding);
            if (named == null && (!string.IsNullOrWhiteSpace(t.FindingA) || !string.IsNullOrWhiteSpace(t.FindingB))) unchecked_++;
            string description = ValueId.Replace(t.Description.Trim(), m => byId.TryGetValue(m.Value, out var g) ? $"\"{g.Value}\"" : "another value");
            tensions.Add(new SynthesisTension
            {
                FindingA = named?.A.Id ?? "",
                FindingB = named?.B.Id ?? "",
                Description = $"{a.Value} against {b.Value}. {description}",
                Between = named is not { } pair || !findings.Any(f => f.Literature == "formal") ? null
                    : pair.A.Literature != pair.B.Literature ? SynthesisTension.ArtAgainstPractice
                    : pair.A.Literature == "formal" ? "within the state of the art" : "within the state of the practice",
            });
        }
        if (outside > 0) notes.Add($"Of the tensions the model gave, {outside} named a value outside the theme; {(outside == 1 ? "it was" : "they were")} left out.");
        if (oneSource > 0) notes.Add($"Of the tensions the model gave, {PaperSelfCheck.Plural(oneSource, "was", "were")} between values of one source only; {(oneSource == 1 ? "it was" : "they were")} left out.");
        if (unchecked_ > 0) notes.Add($"Of the tensions the model gave, {unchecked_} named findings that are not example quotes of their two values from two sources; {(unchecked_ == 1 ? "it is" : "they are")} not cited.");
        return tensions;
    }

    public static (SynthesisFinding A, SynthesisFinding B)? NamedPair(ModelTension tension, ValueGroup a, ValueGroup b, IReadOnlyDictionary<string, SynthesisFinding> byFinding)
    {
        string fa = tension.FindingA?.Trim() ?? "", fb = tension.FindingB?.Trim() ?? "";
        static bool Shown(ValueGroup g, string id) => id.Length > 0 && g.Findings.Contains(id) && g.Samples.Any(s => s.StartsWith(id + " ", StringComparison.Ordinal));
        if (!Shown(a, fa) || !Shown(b, fb) || !byFinding.TryGetValue(fa, out var x) || !byFinding.TryGetValue(fb, out var y) || x.Address == y.Address) return null;
        return (x, y);
    }
}

public sealed class ValueGroup
{
    public string Id { get; set; } = "";
    public string Attribute { get; set; } = "";
    public string Value { get; set; } = "";
    public List<string> Findings { get; set; } = new();
    public int Sources { get; set; }
    public List<string> Samples { get; set; } = new();

    public string Label => $"{Attribute}: {Value} ({Findings.Count} finding{(Findings.Count == 1 ? "" : "s")})";
}

public sealed class ModelThemeList
{
    public List<ModelThemeName> Themes { get; set; } = new();

    public static string? Problem(ModelThemeList a)
    {
        if (a.Themes.Count is 0 or > MultivocalSynthesiser.MaxThemesPerQuestion) return $"give one to {MultivocalSynthesiser.MaxThemesPerQuestion} themes.";
        if (a.Themes.Any(t => string.IsNullOrWhiteSpace(t.Name))) return "every theme needs a name.";
        var repeated = a.Themes.GroupBy(t => t.Name.Trim(), StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (repeated != null) return $"two themes are called \"{repeated.Key}\".";
        var counting = a.Themes.FirstOrDefault(t => Counts.IsMatch(t.Name) || Counts.IsMatch(t.Description));
        return counting != null ? $"the theme \"{counting.Name.Trim()}\" says how many sources support it; describe only what it covers, the sources are counted in code." : null;
    }

    internal static readonly Regex Counts = new(
        @"\b(majority|minority|consensus)\b|\b(most|many|few|several|all|some|\d+)\s+(of\s+the\s+)?(sources|studies|authors|practitioners|papers|posts|repositories|articles)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
}

public sealed class ModelThemeName
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
}

public sealed class ModelPlacement
{
    public List<ModelPlaced> Placements { get; set; } = new();

    public static string? Problem(ModelPlacement a, IReadOnlySet<string> groups, IReadOnlySet<string> themes)
    {
        var unknown = a.Placements.Select(p => p.Group.Trim()).FirstOrDefault(g => !groups.Contains(g));
        if (unknown != null) return $"\"{unknown}\" is not one of the values to place.";
        var missing = groups.Where(g => a.Placements.All(p => p.Group.Trim() != g)).ToList();
        if (missing.Count > 0) return $"values {string.Join(", ", missing)} are not placed; give every value its themes, or none with the reason.";
        var badTheme = a.Placements.SelectMany(p => p.Themes).Select(t => t.Trim()).FirstOrDefault(t => !themes.Contains(t));
        if (badTheme != null) return $"\"{badTheme}\" is not one of the themes; use the names exactly as given.";
        if (a.Placements.Any(p => p.Themes.Count == 0 && string.IsNullOrWhiteSpace(p.Reason))) return "a value in no theme needs the reason.";
        return null;
    }
}

public sealed class ModelPlaced
{
    public string Group { get; set; } = "";
    public List<string> Themes { get; set; } = new();
    public string? Reason { get; set; }
}

public sealed class ModelTensions
{
    public List<ModelTension> Tensions { get; set; } = new();

    public const int MaxDescriptionChars = 300;

    private static readonly Regex SentenceBreak = new(@"[.!?]\s+(?=[A-Z])", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static string? Problem(ModelTensions a)
    {
        foreach (var t in a.Tensions)
        {
            if (string.IsNullOrWhiteSpace(t.GroupA) || string.IsNullOrWhiteSpace(t.GroupB)) return "every tension needs the ids of its two values in groupA and groupB.";
            string description = t.Description.Trim();
            if (description.Length == 0) return $"the tension between {t.GroupA.Trim()} and {t.GroupB.Trim()} needs a description.";
            if (description.Length > MaxDescriptionChars) return $"the description of the tension between {t.GroupA.Trim()} and {t.GroupB.Trim()} is too long; use one sentence of at most {MaxDescriptionChars} characters.";
            if (SentenceBreak.IsMatch(description)) return $"the description of the tension between {t.GroupA.Trim()} and {t.GroupB.Trim()} has more than one sentence; use one.";
            if (ModelThemeList.Counts.IsMatch(description)) return $"the tension between {t.GroupA.Trim()} and {t.GroupB.Trim()} says how many sources hold a view; say only how they disagree, the sources are counted in code.";
        }
        return null;
    }
}

public sealed class ModelTension
{
    public string GroupA { get; set; } = "";
    public string GroupB { get; set; } = "";
    public string? FindingA { get; set; }
    public string? FindingB { get; set; }
    public string Description { get; set; } = "";
}
