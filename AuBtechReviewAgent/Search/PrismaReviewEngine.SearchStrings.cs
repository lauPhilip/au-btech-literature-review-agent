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
            You are assisting a systematic literature review search strategy. Following a "survey the topic from multiple perspectives before searching" approach, propose additional search-query phrasings that would surface relevant papers the primary query alone would miss.

            PRIMARY SEARCH QUERY: "{{initialQuery}}"
            REVIEW OBJECTIVE: "{{explicitObjective}}"
            INCLUSION THRESHOLDS: "{{inclusionCriteria}}"

            {{PromptSafety.ReviewerInputNotice}}

            TASK: Propose exactly 3 additional, distinct search-query phrasings - for example a synonym/terminology variant, a narrower sub-topic or application-domain variant, and a methodology- or evaluation-focused variant. Each must stay tightly scoped to the same review objective; do not drift into unrelated topics. Keep each phrasing short enough to work as a literal database search string (roughly 3-8 words).

            Respond ONLY with a valid minified JSON object matching this structure exactly:
            { "perspectives": ["query variant 1", "query variant 2", "query variant 3"] }
            """;

        try
        {
            var answer = await LlmJson.GetAsync<PerspectivesAnswer>(chatService, prompt, JsonMode(0.2), a =>
                a.Perspectives == null || a.Perspectives.Count == 0 ? "perspectives must be a non-empty list of strings." :
                a.Perspectives.Any(p => string.IsNullOrWhiteSpace(p) || p.Length > 200) ? "each perspective must be a short search string." : null);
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
