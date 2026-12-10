using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.ChatCompletion;

#pragma warning disable SKEXP0070
using Microsoft.SemanticKernel.Connectors.MistralAI;

namespace AuBtechReviewAgent;

// The search strings: the primary query followed by the reviewer's extra strings, without repeats and at most
// ReviewInputGuard.MaxSearchStrings extra, or extra strings proposed by the model.
// The model proposes three phrasings in a STORM-style, perspective-guided way (a terminology variant, a narrower
// sub-topic, a methodology framing) so the search finds papers the primary phrase alone would miss. The form can ask for
// them before a run (the caller limits how often). Rules: the reviewer's text is passed as data (PromptSafety), the answer
// is JSON validated in code (LlmJson), and on any failure the primary query is used alone, so a flaky call never blocks
// the run. A preview asks the provider of the reviewer's own key when they gave one (ModelChoice, #1366).
// Since issue #1027 the model writes each string as concept blocks, (synonym OR "a phrase") AND (synonym OR synonym), from
// the review's own concepts and the field's words: plain phrasings of the topic missed most studies of the benchmark
// reviews. A string that looks Boolean but breaks BooleanQuery's rules is sent back with the reason; a plain one is kept.
public partial class PrismaReviewEngine
{
    internal static List<string> WithPrimaryQuery(string query, IEnumerable<string> extra)
    {
        var all = new List<string> { query };
        foreach (var s in extra)
        {
            string clean = s.Trim();
            if (clean.Length > 0 && !all.Any(a => a.Equals(clean, StringComparison.OrdinalIgnoreCase))) all.Add(clean);
        }
        return all.Take(ReviewInputGuard.MaxSearchStrings + 1).ToList();
    }

    public async Task<List<string>> PreviewSearchStringsAsync(string query, string objective, string inclusion, UserApiKeys? userKeys)
    {
        string modelKey = UseModelOrServer(userKeys);
        IChatCompletionService chat = ChatFactory != null ? ChatFactory(modelKey) : LlmFactory.Create(Llm, modelKey);
        string cleanQuery = ReviewInputGuard.Normalize(query, singleLine: true);
        var all = await GenerateSearchPerspectivesAsync(chat, cleanQuery,
            ReviewInputGuard.Normalize(objective, singleLine: false), ReviewInputGuard.Normalize(inclusion, singleLine: false));
        return all.Skip(1).ToList();
    }

    private sealed class PerspectivesAnswer
    {
        public List<string>? Perspectives { get; set; }
    }

    private async Task<List<string>> GenerateSearchPerspectivesAsync(IChatCompletionService chatService, string initialQuery, string explicitObjective, string inclusionCriteria)
    {
        var perspectives = new List<string> { initialQuery };

        var prompt = $$"""
            You are assisting a systematic literature review search strategy. Following a "survey the topic from multiple perspectives before searching" approach, propose additional search strings that would surface relevant papers the primary query alone would miss.

            PRIMARY SEARCH QUERY: "{{initialQuery}}"
            REVIEW OBJECTIVE: "{{explicitObjective}}"
            INCLUSION THRESHOLDS: "{{inclusionCriteria}}"

            {{PromptSafety.ReviewerInputNotice}}

            TASK: Propose exactly 3 additional search strings, each written as concept blocks, the way a systematic review builds its database search. Take the review's main concepts from the objective and the inclusion thresholds (usually 2, at most 3, for example the technology and what it is applied to). For each concept list the words authors in the field actually use: synonyms, acronyms, narrower named methods or tools, and spelling variants. Put the terms of one concept in brackets joined with OR, join the concepts with AND, put every phrase of two or more words in double quotes, and write AND and OR in capitals. Do not use NOT or wildcards; write out the word forms instead (for example "digital twin" OR "digital twins"). Example of the form only: ("digital twin" OR "virtual replica" OR "cyber-physical model") AND (maintenance OR "fault detection" OR "condition monitoring")
            String 1 is the broadest: every main concept, each with its widest set of terms. String 2 uses the field's specific vocabulary (named methods, models, devices or sub-domains) for the same concepts. String 3 covers the application setting or the outcomes the review asks about. Each string must stay within the review's scope and be at most 200 characters.

            Respond ONLY with a valid minified JSON object matching this structure exactly:
            { "perspectives": ["query variant 1", "query variant 2", "query variant 3"] }
            """;

        try
        {
            var answer = await LlmJson.GetAsync<PerspectivesAnswer>(chatService, prompt, JsonMode(0.2), a =>
                a.Perspectives == null || a.Perspectives.Count == 0 ? "perspectives must be a non-empty list of strings." :
                a.Perspectives.Any(p => string.IsNullOrWhiteSpace(p) || p.Length > ReviewInputGuard.MaxSearchString) ? $"each search string must be at most {ReviewInputGuard.MaxSearchString} characters." :
                a.Perspectives.Select(p => BooleanQuery.LooksBoolean(p) ? BooleanQuery.Parse(p, out _) : null).FirstOrDefault(problem => problem != null) is { } broken ? $"a search string breaks the concept-block form: {broken}." : null);
            foreach (var variant in answer.Perspectives!.Take(3))
            {
                if (!perspectives.Any(p => p.Equals(variant.Trim(), StringComparison.OrdinalIgnoreCase)))
                    perspectives.Add(variant.Trim());
            }
        }
        catch (Exception ex)
        {
            _log.LogWarning("Search strings: falling back to the primary query only: {Message}", LogText.Sanitize(ex.Message));
        }

        return perspectives;
    }

    internal static MistralAIPromptExecutionSettings JsonMode(double temperature) => LlmJson.JsonMode(temperature);
}
