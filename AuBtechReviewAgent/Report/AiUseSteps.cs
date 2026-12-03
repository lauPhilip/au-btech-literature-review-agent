using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace AuBtechReviewAgent;

/// <summary>
/// The model's use step by step, for the statement on AI use (RAISE 8a and 8b, Flemyng et al. 2025): which model took each
/// step, on which days, and how many calls. Written in code from the run's call log (llm-calls.json), never by the model.
/// </summary>
public static class AiUseSteps
{
    /// <summary>One step of the review, the models that took it (as the service reported them) and the days of its first and last call.</summary>
    public sealed record Step(string Name, IReadOnlyList<string> Models, DateTime First, DateTime Last, int Calls);

    // The recorder writes the day as "2026-11-01 10:00:00.000 UTC". The call log names the stage of each call; this puts the stages in the order of the review's steps.
    private static readonly (string Name, string[] Stages)[] Order =
    {
        ("search strings", new[] { "search-perspectives" }),
        ("screening", new[] { "peer-review-filter", "screening", "screening-second" }),
        ("data extraction and quality appraisal", new[] { "extraction" }),
        ("synthesis", new[] { "outline", "thematic", "theme", "coverage-fill" }),
        ("writing", new[] { "report-draft", "cited-sections", "discussion", "closing", "front-matter", "practitioner-summary", "artifact", "automated-peer-review", "style" }),
        ("citation check", new[] { "citation" }),
    };

    /// <summary>The steps that had calls, in the order of the review. A call of an unknown stage is counted under "other steps".</summary>
    public static IReadOnlyList<Step> From(IEnumerable<LlmCallRecord>? calls)
    {
        var groups = new Dictionary<string, List<LlmCallRecord>>();
        foreach (var call in calls ?? Array.Empty<LlmCallRecord>())
        {
            string name = Order.FirstOrDefault(o => o.Stages.Any(s => call.Stage == s || call.Stage.StartsWith(s + "-", StringComparison.Ordinal))).Name ?? "other steps";
            if (!groups.TryGetValue(name, out var list)) groups[name] = list = new List<LlmCallRecord>();
            list.Add(call);
        }
        var steps = new List<Step>();
        foreach (var name in Order.Select(o => o.Name).Append("other steps"))
        {
            if (!groups.TryGetValue(name, out var list)) continue;
            var days = list.Select(c => DateTime.TryParseExact(c.StartedUtc.Length >= 10 ? c.StartedUtc[..10] : "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : (DateTime?)null)
                .Where(d => d.HasValue).Select(d => d!.Value).ToList();
            var models = list.Select(ModelName).Where(m => m.Length > 0).Distinct().ToList();
            steps.Add(new Step(name, models, days.Count > 0 ? days.Min() : default, days.Count > 0 ? days.Max() : default, list.Count));
        }
        return steps;
    }

    /// <summary>How many steps have a day on file, which is what the RAISE table needs to call the dates reported.</summary>
    public static int DatedSteps(IReadOnlyList<Step> steps) => steps.Count(s => s.First != default);

    /// <summary>The model as the call asked for it, with the exact name the service answered with when that differs.</summary>
    private static string ModelName(LlmCallRecord call)
    {
        string asked = call.ModelRequested?.Trim() ?? "";
        string reported = call.ModelReported?.Trim() ?? "";
        return reported.Length == 0 || reported == asked ? asked : asked.Length == 0 ? reported : $"{asked} (answered as {reported})";
    }

    /// <summary>The call log of a run folder, or none when it is missing or cannot be read.</summary>
    public static IReadOnlyList<LlmCallRecord> Load(string workspace)
    {
        string path = Path.Join(workspace, "llm-calls.json");
        if (!File.Exists(path)) return Array.Empty<LlmCallRecord>();
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("Calls", out var calls) || calls.ValueKind != JsonValueKind.Array) return Array.Empty<LlmCallRecord>();
            return calls.Deserialize<List<LlmCallRecord>>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new List<LlmCallRecord>();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return Array.Empty<LlmCallRecord>();
        }
    }

    /// <summary>The sentences on each step, with the model, the days and the number of calls. Empty when the run kept no call log.</summary>
    public static string StepSentences(IReadOnlyList<Step> steps)
    {
        if (steps.Count == 0) return "";
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("The call log of the run records which model took each step. ");
        // One sentence for each model and span of days, listing the steps it took.
        foreach (var group in steps.GroupBy(st => (Models: string.Join(" and ", st.Models), st.First, st.Last)))
        {
            string models = group.Key.Models.Length == 0 ? "A model that was not named" : group.Key.Models;
            string when = group.Key.First == default ? "" : group.Key.First == group.Key.Last ? $" on {group.Key.First.ToString("d MMMM yyyy", inv)}"
                : $" from {group.Key.First.ToString("d MMMM yyyy", inv)} to {group.Key.Last.ToString("d MMMM yyyy", inv)}";
            string verb = group.First().Models.Count > 1 ? "were" : "was";
            var parts = group.Select(st => $"{st.Name} ({st.Calls} {(st.Calls == 1 ? "call" : "calls")})");
            sb.Append(inv, $"{models} {verb} used{when} for {JoinList(parts.ToList())}. ");
        }
        return sb.ToString();
    }

    private static string JoinList(IReadOnlyList<string> items) =>
        items.Count == 1 ? items[0] : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];
}
