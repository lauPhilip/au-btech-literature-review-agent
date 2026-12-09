using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Help for a topic that finds too little (issue #1384). A business topic once found thousands of records but almost none
// that fit, because the field writes about it in other words; the run went on and wrote a review with nothing in it.
// When screening leaves fewer than MinIncluded studies, the model proposes MinSuggestions to MaxSuggestions reframed
// search phrases from the question, the criteria, the strings searched and the titles screening left out. Each has a
// kind (the field's own term, a broader term, a related angle) and a one-line reason. The answer is JSON checked in
// code: lengths, distinct phrases, never the original query, nothing that reads like an instruction (PromptSafety).
// The reviewer's text and the titles go in as data. Code, not the model, then counts each phrase's matches in every
// database the run searched, read from the database's own total (SearchTotals); a count that fails is on file as
// failed, never guessed. reframe.json and the ledger hold the counts, the suggestions, the person's choice and the
// outcome sentence, written in code. A failed model call leaves the file with its error and no suggestions; the person
// can still type a phrase of their own. Nothing here changes a screening decision.
public sealed record ReframeCount(string Source, int? Total, string? Error = null);

public sealed class ReframeSuggestion
{
    public string Query { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Why { get; set; } = "";
    public List<ReframeCount> Matches { get; set; } = new();
}

public sealed class ReframeFile
{
    public const string FileName = "reframe.json";
    public const string Continued = "continue";
    public const string Reframed = "reframe";

    public string Query { get; set; } = "";
    public int Identified { get; set; }
    public int Included { get; set; }
    public int Threshold { get; set; }
    public string Asked { get; set; } = "";
    public List<ReframeCount> QueryMatches { get; set; } = new();
    public List<ReframeSuggestion> Suggestions { get; set; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Error { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Choice { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ChosenQuery { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Outcome { get; set; }
}

public sealed record ReframeChoice(bool Continue, string? Query);

public static class TopicReframe
{
    public const int MinIncluded = 3;
    public const int MinSuggestions = 3;
    public const int MaxSuggestions = 5;
    public const int MaxQueryLength = 120;
    public const int MaxWhyLength = 200;
    public const int MaxTitles = 12;
    public const string Stage = "reframe";
    public static readonly string[] Kinds = { "field term", "broader", "related angle" };

    public sealed class Answer
    {
        public List<Item>? Suggestions { get; set; }
    }

    public sealed class Item
    {
        public string? Query { get; set; }
        public string? Kind { get; set; }
        public string? Why { get; set; }
    }

    public static bool TooFew(ReviewState state) => state.Stats.Included < MinIncluded;

    public static string Prompt(ReviewState state)
    {
        var excluded = state.Phases.Screening.Where(l => l.Decision == "Excluded" && !string.IsNullOrWhiteSpace(l.Title))
            .Select(l => "- " + l.Title.Trim()).Take(MaxTitles).ToList();
        string questions = state.ResearchQuestions.Count == 0 ? "(none given)" : string.Join("\n", state.ResearchQuestions.Select(q => "- " + q));
        string strings = string.Join("\n", state.SearchPerspectives.Select(s => "- " + s));
        string reviewer = $"""
            SEARCH QUERY: {state.SearchQuery}
            OBJECTIVE: {state.ReviewObjective}
            RESEARCH QUESTIONS:
            {questions}
            INCLUDE: {state.InclusionCriteria}
            EXCLUDE: {state.ExclusionCriteria}
            SEARCH STRINGS SENT TO EVERY DATABASE:
            {strings}
            """;
        return $$"""
            A literature review searched {{state.Stats.TotalIdentified}} records, but screening kept only {{state.Stats.Included}} that fit the criteria. That is too few to write a review. Help the person reframe the search so it finds the studies the field has published on this subject.

            {{PromptSafety.ReviewerInputNotice}}

            {{PromptSafety.DataOnlyNotice}}

            THE REVIEW AS THE PERSON TYPED IT:
            {{PromptSafety.Wrap(reviewer, "the reviewer's question and criteria")}}

            TITLES SCREENING LEFT OUT:
            {{PromptSafety.Wrap(excluded.Count == 0 ? "(none)" : string.Join("\n", excluded), "excluded record titles")}}

            TASK: Propose {{MinSuggestions}} to {{MaxSuggestions}} new search phrases, each a literal database search string of 2 to 8 words. Use these kinds:
            - "field term": the words researchers in this field use for the same subject, when the query uses everyday or uncommon words.
            - "broader": a wider version of the subject, when the query is too specific.
            - "related angle": a closely related subject that would answer the same questions.
            Stay on the person's subject. Do not repeat the search query or the search strings already sent. For each phrase give one short sentence, in plain English, on why it may find more.

            Respond ONLY with a valid minified JSON object: {"suggestions":[{"query":"search phrase","kind":"field term, broader or related angle","why":"one short sentence"}]}
            """;
    }

    public static string? Problem(Answer a, ReviewState state)
    {
        var items = a.Suggestions;
        if (items == null || items.Count < MinSuggestions || items.Count > MaxSuggestions) return $"suggestions must list {MinSuggestions} to {MaxSuggestions} items.";
        var seen = new HashSet<string>(state.SearchPerspectives.Append(state.SearchQuery).Select(Key));
        foreach (var item in items)
        {
            string query = ReviewInputGuard.Normalize(item.Query, singleLine: true).Trim();
            if (query.Length == 0 || query.Length > MaxQueryLength) return $"each query must be a search phrase of at most {MaxQueryLength} characters.";
            if (!seen.Add(Key(query))) return $"\"{query}\" repeats the search query, a string already sent or another suggestion.";
            if (PromptSafety.Find(query) != null) return $"\"{query}\" must be a search phrase only.";
            if (!LlmJson.OneOf(item.Kind?.Trim().ToLowerInvariant(), Kinds)) return "kind must be \"field term\", \"broader\" or \"related angle\".";
            if (string.IsNullOrWhiteSpace(item.Why) || item.Why.Length > MaxWhyLength) return $"why must be one sentence of at most {MaxWhyLength} characters.";
        }
        return null;
    }

    public static async Task<ReframeFile> RunAsync(IChatCompletionService chat, IReadOnlyList<IAcademicSource> sources, ReviewState state, string workspace, CancellationToken stop)
    {
        var file = new ReframeFile
        {
            Query = state.SearchQuery,
            Identified = state.Stats.TotalIdentified,
            Included = state.Stats.Included,
            Threshold = MinIncluded,
            Asked = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC"),
        };
        try
        {
            Answer answer;
            using (LlmStage.Begin(Stage))
                answer = await LlmJson.GetAsync<Answer>(chat, Prompt(state), LlmJson.JsonMode(0.2), a => Problem(a, state));
            file.Suggestions = answer.Suggestions!.Select(i => new ReframeSuggestion
            {
                Query = ReviewInputGuard.Normalize(i.Query, singleLine: true).Trim(),
                Kind = i.Kind!.Trim().ToLowerInvariant(),
                Why = ReviewInputGuard.Normalize(i.Why, singleLine: true).Trim(),
            }).ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            file.Error = $"No suggestions: the model's answer failed its checks or the call failed ({LogText.Sanitize(ex.Message)}).";
        }
        file.QueryMatches = await CountAsync(sources, state.SearchQuery, stop);
        foreach (var suggestion in file.Suggestions) suggestion.Matches = await CountAsync(sources, suggestion.Query, stop);
        return Save(file, workspace);
    }

    public static async Task<List<ReframeCount>> CountAsync(IReadOnlyList<IAcademicSource> sources, string query, CancellationToken stop)
    {
        var counts = await Task.WhenAll(sources.Select(async source =>
        {
            stop.ThrowIfCancellationRequested();
            try
            {
                await source.FetchPapersAsync(query, 1);
                var raw = source.LastRawResponses;
                return new ReframeCount(source.SourceName, raw.Count > 0 ? SearchTotals.From(raw[0]) : null);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return new ReframeCount(source.SourceName, null, $"not counted: {LogText.Sanitize(ex.Message)}");
            }
        }));
        return counts.ToList();
    }

    public static string? CleanQuery(string? text)
    {
        string query = ReviewInputGuard.Normalize(text, singleLine: true).Trim();
        if (query.Length > MaxQueryLength) query = query[..MaxQueryLength].TrimEnd();
        return query.Length == 0 ? null : query;
    }

    public static string OutcomeOf(ReframeFile file, ReframeChoice? choice, int hours) => choice switch
    {
        null => $"Nobody answered within {hours} hours, so the run went on with {Studies(file.Included)}.",
        { Continue: true } => $"The person who started the run chose to go on with {Studies(file.Included)}.",
        _ => $"The person who started the run stopped it to search again for \"{file.ChosenQuery}\".",
    };

    public static ReframeFile Save(ReframeFile file, string workspace)
    {
        try { File.WriteAllText(Path.Join(workspace, ReframeFile.FileName), JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { file.Error ??= $"{ReframeFile.FileName} was not saved: {ex.Message}"; }
        return file;
    }

    private static string Studies(int n) => n == 1 ? "1 included study" : $"{n} included studies";

    private static string Key(string text) => string.Join(' ', text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
