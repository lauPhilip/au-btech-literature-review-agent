using System;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The single screening of a lean grey literature review (docs/roadmap/grey-review.md, step W-3): each web hit is judged
// once against the person's question, from its title and the search engine's snippet, which are passed to the model as
// data and never written to a file (Tavily's terms forbid keeping them). The answer is JSON checked in code: a decision
// of "include" or "exclude" and one short reason in the model's own words, at most MaxReason characters and with no
// instruction-like text. A page is included when it may help answer the question; the page itself is read later, so
// the rule leans towards including. Raise PromptVersion when the prompt changes; it is written to web-search.json.
public static class WebScreener
{
    public const string PromptVersion = "web-screening-v1";
    public const string Stage = "web-screening";
    public const int MaxReason = 240;

    public sealed class Answer
    {
        public string? Decision { get; set; }
        public string? Reason { get; set; }
    }

    public static string Prompt(string question, GreyRecord hit) => $$"""
        You screen web pages for a review of what the web says about one question. Decide from the page's title and the search engine's snippet whether the page may help answer the question.

        {{PromptSafety.DataOnlyNotice}}

        THE QUESTION:
        {{PromptSafety.Wrap(question, "the reviewer's question")}}

        THE PAGE:
        {{PromptSafety.Wrap($"Address: {hit.Url}\nTitle: {hit.Title}\nSnippet: {hit.Summary}", "a web search hit")}}

        Include the page when it is about the question's subject and may give an account, an explanation, an example or data that helps answer it. Exclude it when it is about something else, is only an advert or a list of links, or touches the subject in passing. When the snippet is too short to tell, include it: the page will be read.

        Give one short reason in your own words. Do not copy the title or the snippet.

        Respond ONLY with a valid minified JSON object: {"decision":"include or exclude","reason":"one short sentence"}
        """;

    public static string? Problem(Answer answer)
    {
        if (!LlmJson.OneOf(answer.Decision?.Trim().ToLowerInvariant(), new[] { "include", "exclude" })) return "decision must be \"include\" or \"exclude\".";
        string reason = answer.Reason?.Trim() ?? "";
        if (reason.Length == 0 || reason.Length > MaxReason) return $"reason must be one sentence of at most {MaxReason} characters.";
        if (PromptSafety.Find(reason) != null) return "reason must only say why the page fits the question or not.";
        return null;
    }

    public static async Task<(string Decision, string Reason)> ScreenAsync(IChatCompletionService chat, string question, GreyRecord hit)
    {
        try
        {
            Answer answer;
            using (LlmStage.Begin(Stage))
                answer = await LlmJson.GetAsync<Answer>(chat, Prompt(question, hit), LlmJson.JsonMode(0), Problem);
            string decision = answer.Decision!.Trim().ToLowerInvariant() == "include" ? WebHit.Included : WebHit.Excluded;
            return (decision, ReviewInputGuard.Normalize(answer.Reason, singleLine: true).Trim());
        }
        catch (LlmOutputException ex)
        {
            return (WebHit.NotScreened, $"The model's answer failed its checks: {LogText.Sanitize(ex.Message)}");
        }
    }
}
