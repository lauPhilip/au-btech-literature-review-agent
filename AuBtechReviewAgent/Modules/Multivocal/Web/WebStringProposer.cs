using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Proposes the web search strings of a lean grey literature review from its question (docs/roadmap/grey-review.md,
// step W-2). The model gives exactly WebReviewPlan.ProposedStrings plain-language strings of two to twelve words, as a
// person would type them into a web search engine, each from another angle of the question. The answer is JSON checked
// in code: the count, the length, distinct strings, no search operators or quotes (Tavily takes plain text, and an
// operator would change what the person sees on the form), and nothing that reads like an instruction (PromptSafety).
// The question goes in as data. The strings are only a proposal: they are shown on the form, the person can edit or
// replace them, and the plan records which of the searched strings were proposed. Nothing is written to a run here.
public static class WebStringProposer
{
    public const string Stage = "web-strings";
    public const int MinWords = 2;
    public const int MaxWords = 12;
    private static readonly string[] Operators = { "\"", " AND ", " OR ", " NOT ", "site:", "inurl:", "intitle:", "filetype:", "(", ")" };

    public sealed class Answer
    {
        public List<string>? Strings { get; set; }
    }

    public static string Prompt(string question) => $$"""
        A person wants to review what the open web says about a question: practitioner blogs, documentation, reports, news and forums. Propose the web search strings for it.

        {{PromptSafety.ReviewerInputNotice}}

        {{PromptSafety.DataOnlyNotice}}

        THE QUESTION AS THE PERSON TYPED IT:
        {{PromptSafety.Wrap(question, "the reviewer's question")}}

        TASK: Propose exactly {{WebReviewPlan.ProposedStrings}} search strings of {{MinWords}} to {{MaxWords}} words in plain language, as a person would type them into a web search engine. Each string looks at the question from another angle, for example its main subject, the words practitioners use for it, and how it is done or measured. Use no quotes, no brackets and no operators such as AND, OR or site:. Stay on the person's question.

        Respond ONLY with a valid minified JSON object: {"strings":["first search string","second search string","third search string"]}
        """;

    public static string? Problem(Answer answer)
    {
        var strings = answer.Strings;
        if (strings == null || strings.Count != WebReviewPlan.ProposedStrings) return $"strings must list exactly {WebReviewPlan.ProposedStrings} search strings.";
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in strings)
        {
            string text = ReviewInputGuard.Normalize(raw, singleLine: true).Trim();
            int words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            if (words < MinWords || words > MaxWords || text.Length > WebReviewPlan.MaxStringLength)
                return $"each search string must have {MinWords} to {MaxWords} words and at most {WebReviewPlan.MaxStringLength} characters.";
            if (Operators.Any(o => $" {text} ".Contains(o, StringComparison.OrdinalIgnoreCase))) return $"\"{text}\" must be plain words, with no quotes, brackets or operators.";
            if (PromptSafety.Find(text) != null) return $"\"{text}\" must be a search string only.";
            if (!seen.Add(text)) return $"\"{text}\" is given twice.";
        }
        return null;
    }

    public static async Task<IReadOnlyList<string>> ProposeAsync(IChatCompletionService chat, string question)
    {
        string clean = ReviewInputGuard.Normalize(question, singleLine: false).Trim();
        if (clean.Length == 0) throw new ArgumentException("Write the question first.");
        Answer answer;
        using (LlmStage.Begin(Stage))
            answer = await LlmJson.GetAsync<Answer>(chat, Prompt(clean), LlmJson.JsonMode(0.2), Problem);
        return answer.Strings!.Select(s => ReviewInputGuard.Normalize(s, singleLine: true).Trim()).ToList();
    }
}
