using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The plan of a lean grey literature review, a web review through Tavily (docs/roadmap/grey-review.md, decision 0026,
// step W-2). It fits one screen: the question, an optional date range, sites to search only or to leave out, how many
// hits each search keeps, and the search strings. The model proposes three strings (WebStringProposer) and the person
// can edit them; a run sends at most MaxStrings, because every string costs one Tavily credit and the free plan gives
// 1,000 a month. Its property names are web-plan.json's JSON names and must not change.
//
// The plan names its recipe ("web"), so a run is never mistaken for one planned with Garousi's method, whose plan is
// multivocal-plan.json; a run planned before this change has no web-plan.json and keeps its own pages. Every typed text
// is cleaned with the same rules as the other forms, and what reads like an instruction to the model is flagged
// (Flags) so the person confirms it before the protocol is written; a flag never changes the plan. The sites go through
// WebSearchFilter, so only bare host names ever reach the search.
public sealed class WebReviewPlan
{
    public const string WebRecipe = "web";
    public const int MaxQuestion = 1000;
    public const int MinStrings = 1;
    public const int MaxStrings = 5;
    public const int ProposedStrings = 3;
    public const int MaxStringLength = 200;
    public const int MinResults = 5;
    public const int DefaultResults = 10;

    public string Recipe { get; set; } = WebRecipe;

    public string Question { get; set; } = "";

    public DateOnly? Since { get; set; }
    public DateOnly? Before { get; set; }

    public List<string> Sites { get; set; } = new();
    public List<string> ExcludedSites { get; set; } = new();

    public int Results { get; set; } = DefaultResults;

    public List<string> SearchStrings { get; set; } = new();

    public List<string> StringsProposed { get; set; } = new();

    public List<string> InputFlags { get; set; } = new();

    [System.Text.Json.Serialization.JsonIgnore]
    public WebSearchFilter Filter => new(Since, Before, Sites, ExcludedSites);

    [System.Text.Json.Serialization.JsonIgnore]
    public int Credits => SearchStrings.Count;

    public bool WasProposed(string searchString) =>
        StringsProposed.Any(p => p.Equals(searchString.Trim(), StringComparison.OrdinalIgnoreCase));

    public static WebReviewPlan Example() => new()
    {
        Question = "How do software teams decide what goes into the context window of an LLM agent, and how do they check that it works?",
        Since = new DateOnly(2024, 1, 1),
        ExcludedSites = new List<string> { "reddit.com" },
        Results = DefaultResults,
        SearchStrings = new List<string> { "context engineering LLM agents practices", "managing the context window of AI agents", "evaluating context for LLM agents" },
    };

    public WebReviewPlan Normalized()
    {
        Recipe = WebRecipe;
        Question = ReviewInputGuard.Normalize(Question, singleLine: false);
        Sites = WebSearchFilter.Clean(Sites).ToList();
        ExcludedSites = WebSearchFilter.Clean(ExcludedSites).Where(s => !Sites.Contains(s)).ToList();
        SearchStrings = Distinct(SearchStrings);
        StringsProposed = Distinct(StringsProposed);
        return this;
    }

    public IReadOnlyList<InputFlag> Flags()
    {
        var flags = new List<InputFlag>(ReviewInputGuard.FlagsIn("Question", ReviewInputGuard.Normalize(Question, singleLine: false),
            ReviewInputGuard.Clean(Question, singleLine: false).Hidden));
        var strings = SearchStrings.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        for (int i = 0; i < strings.Count; i++)
        {
            var clean = ReviewInputGuard.Clean(strings[i], singleLine: true);
            flags.AddRange(ReviewInputGuard.FlagsIn($"Search string {i + 1}", clean.Text, clean.Hidden));
        }
        return flags;
    }

    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        if (Recipe != WebRecipe) problems.Add("The kind of review is unknown.");
        if (Question.Trim().Length == 0) problems.Add("Write the question the review should answer.");
        if (Question.Length > MaxQuestion) problems.Add($"Keep the question under {MaxQuestion} characters.");
        if (SearchStrings.Count < MinStrings) problems.Add("Give at least one search string.");
        if (SearchStrings.Count > MaxStrings) problems.Add($"Use at most {MaxStrings} search strings; each one costs a search.");
        if (SearchStrings.Any(s => s.Length > MaxStringLength)) problems.Add($"Keep every search string under {MaxStringLength} characters.");
        if (Results is < MinResults or > TavilySource.MaxResults) problems.Add($"Keep between {MinResults} and {TavilySource.MaxResults} hits per search string.");
        if (Since is { } since && Before is { } before && since >= before) problems.Add("The start date must come before the end date.");
        if (Before is { } end && end > DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1)) problems.Add("The end date cannot be in the future.");
        if (Sites.Count > WebSearchFilter.MaxSites || ExcludedSites.Count > WebSearchFilter.MaxSites) problems.Add($"Name at most {WebSearchFilter.MaxSites} sites in each list.");
        return problems;
    }

    private static List<string> Distinct(IEnumerable<string> strings)
    {
        var result = new List<string>();
        foreach (var text in strings.Select(s => ReviewInputGuard.Normalize(s ?? "", singleLine: true).Trim()))
            if (text.Length > 0 && !result.Contains(text, StringComparer.OrdinalIgnoreCase)) result.Add(text);
        return result;
    }
}
