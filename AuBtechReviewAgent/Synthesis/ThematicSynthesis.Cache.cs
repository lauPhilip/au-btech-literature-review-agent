using System;
using System.Threading.Tasks;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Reuse of the coding and codebook answers (issue #445's follow-up). Two runs on the same studies extracted the same
// values from the cache, but the coding and codebook calls still varied, so the themes differed. Each answer is now
// kept in the review cache under its stage, the model and the whole prompt (which holds the findings, the questions and
// the criteria), and a rerun with the same inputs gets the same codes and themes. Only an answer that passed the step's
// validator is stored, and a reused one has to pass it again before it is used. CodingPromptVersion and
// CodebookPromptVersion are raised whenever their prompt changes, so an answer from the old prompt is not reused.
// Without the cache (null) every step asks the model, as before. The methods sentence on reused answers is written in
// code, and is empty when nothing was reused, so the text of a run without the cache, or of a first run, is as before.
public sealed record SynthesisCache(ReviewCache Cache, string? Model);

public static partial class ThematicSynthesis
{
    public const string CodingPromptVersion = "thematic-coding-v1";

    public const string CodebookPromptVersion = "thematic-codebook-v2";

    public const string CodingCacheKind = "thematic-coding";
    public const string CodebookCacheKind = "thematic-codebook";

    public static string ReuseSentence(SynthesisReuse? reuse)
    {
        if (reuse == null || (reuse.CodingAnswersReused == 0 && !reuse.CodebookReused)) return "";
        const string Why = "from an earlier identical answer";
        const string Same = " (same findings, research questions, criteria, model and prompt version); a reused answer passed the same checks in code again and is marked in thematic-codebook.json.";
        if (reuse.CodingAnswersReused == 0) return $"The codebook was reused {Why}{Same}";
        string verb = reuse.CodingAnswersReused == 1 ? "was" : "were";
        string codebook = reuse.CodebookReused ? ", and so was the codebook" : "";
        return $"Of the coding answers, {reuse.CodingAnswersReused} of {reuse.CodingAnswers} {verb} reused {Why}{codebook}{Same}";
    }

    private static async Task<(T Answer, bool FromCache)> CachedAnswerAsync<T>(IChatCompletionService chat, string prompt,
        PromptExecutionSettings settings, Func<T, string?> validate, SynthesisCache? cache, string kind, string version) where T : class
    {
        var store = cache?.Cache is { Enabled: true } enabled ? enabled : null;
        string key = ReviewCache.Key(version, kind, cache?.Model, prompt);
        if (store != null && store.TryGet<T>(kind, key, out var cached) && cached != null && validate(cached) == null)
            return (cached, true);
        var answer = await LlmJson.GetAsync(chat, prompt, settings, validate);
        store?.Set(kind, key, answer);
        return (answer, false);
    }
}
