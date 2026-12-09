using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Screening one source once or twice, with the systematic review's steps and answer format, and applying the answers.
// The prompt describes the record as what it is: it is judged on its subject against the criteria, not on being grey
// literature, and an academic record of the formal pool (block I-3) gets the same criteria, steps and answer format,
// introduced as academic. Each call asks for temperature 0 (a model that takes none runs at its default, and the
// screening file says so, #1376) and is labelled with its stage, as in the systematic review, so a chat service routed
// by stage (StageRoutedChatService) sends it to the fast model, inside the runner or outside it.
// The cache key holds the model that answers the stage, so a decision of the main model is not reused as the fast
// model's, and the fingerprint of the prompt's fixed text, so an edit to it, or to the steps shared with the systematic
// review, is never answered from the cache.
//
// The first screening's steps are the systematic review's (PrismaReviewEngine.ScreeningProcedure) with a step for
// positive evidence, as its second screener has, and a rule for a record with no summary. A live run with broad
// criteria included 65% of its sources, and a source with no summary was decided on its title alone. The systematic
// review's steps are not changed. A source excluded for too little information has low confidence, so it is screened a
// second time and marked uncertain (MultivocalSecondScreening.TargetReason). The academic prompt's version is part of
// the cache key: v2 targeted second screenings, v3 the first screening looks for positive evidence.
//
// The rules are the systematic review's: a disagreement keeps the source and flags it; a source screened once takes its
// one decision; a failed call, first or second, leaves it not screened and logged, and does not stop the screening. The
// same source under two addresses is spotted by its title in lower-case letters and digits; a short title needs its
// producer too, since two blogs can share a title such as "Context engineering", while a long title is enough on its
// own, since the same report is often listed by two searches with its producer written differently (seen in a live run:
// one white paper at a DOI in OpenAlex and at its record on Zenodo). A source with no title has no such key.
public sealed partial class MultivocalScreener
{
    public const string FormalPromptVersion = "formal-screening-v3";

    public const string FirstProcedure = """
        TASK:
        1. Look for positive evidence: what in the record shows that the source's main subject meets the inclusion thresholds. A passing mention of the topic, or a source that only might be relevant, is not positive evidence.
        2. Decide Included only when there is positive evidence and no exclusion threshold applies. Otherwise decide Excluded.
        3. If the record has no summary and the title alone gives no positive evidence, decide Excluded with the reason "too-little-information" and confidence "low".
        4. Create a brief 1-2 sentence executive summary of the source.
        5. Say how confident you are: "high", "medium" or "low" (low when the record is too thin to judge).
        6. If Excluded, name the main reason: "off-topic" (not about the review's subject), "inclusion-not-met" (on topic but misses an inclusion threshold), "exclusion-matched" (an exclusion threshold applies) or "too-little-information" (the record is too thin to show it qualifies).
        """;

    public const string FirstStage = "screening";
    public const string SecondStage = "screening-second";

    private sealed record Screened(ScreeningAnswer? Answer, bool FromCache, IReadOnlyList<string> Flags, string? Error);

    private Task<Screened> ScreenFirstAsync(IChatCompletionService chat, MultivocalPlan plan, GreyRecord record) =>
        ScreenOnceAsync(chat, plan, record, secondScreener: false);

    private Task<Screened> ScreenSecondAsync(IChatCompletionService chat, MultivocalPlan plan, GreyRecord record) =>
        ScreenOnceAsync(chat, plan, record, secondScreener: true);

    private async Task<Screened> ScreenOnceAsync(IChatCompletionService chat, MultivocalPlan plan, GreyRecord record, bool secondScreener)
    {
        var flags = PromptSafety.Scan(record.Title, record.Summary, record.Producer);
        try
        {
            var (answer, hit) = await ScreenCachedAsync(chat, plan, record, secondScreener);
            return new Screened(answer, hit, flags, null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            string message = ex.Message.Replace('\r', ' ').Replace('\n', ' ');
            _log.LogWarning("Grey screening failed for '{Title}': {Message}", record.Title.Replace('\r', ' ').Replace('\n', ' '), message);
            return new Screened(null, false, flags, message);
        }
    }

    private async Task<(ScreeningAnswer Answer, bool FromCache)> ScreenCachedAsync(IChatCompletionService chat, MultivocalPlan plan, GreyRecord r, bool secondScreener)
    {
        string version = r.Kind == MultivocalSearcher.FormalKind ? FormalPromptVersion : PromptVersion;
        string stage = secondScreener ? SecondStage : FirstStage;
        string key = ReviewCache.Key(version, TemplateSha256(r.Kind == MultivocalSearcher.FormalKind, secondScreener), secondScreener ? "second" : "first", _modelFor(stage), plan.InclusionCriteria, plan.ExclusionCriteria,
            r.Title, r.Summary, r.Site, r.Kind, r.Producer, r.Published?.ToString("yyyy-MM-dd"));
        if (_cache.TryGet<ScreeningAnswer>("grey-screening", key, out var cached) && cached != null && ScreeningAnswer.Validate(cached) == null)
            return (cached.Normalized(), true);
        ScreeningAnswer answer;
        using (LlmStage.Begin(stage))
            answer = await ScreenGreyAsync(chat, r, plan.InclusionCriteria, plan.ExclusionCriteria, secondScreener);
        _cache.Set("grey-screening", key, answer);
        return (answer, false);
    }

    public static string Prompt(GreyRecord r, string inclusion, string exclusion, bool secondScreener)
    {
        bool formal = r.Kind == MultivocalSearcher.FormalKind;
        string kind = formal ? "Academic literature, from a bibliographic database"
            : MultivocalGuidelines.GreyTypes.FirstOrDefault(t => t.Key == r.Kind).Label ?? r.Kind;
        string intro = formal
            ? """
              Evaluate the following academic source (a journal or conference paper, a preprint or a book chapter found in a bibliographic database) against the reviewer's selection criteria for a multivocal literature review.
              Judge it by its subject against the criteria, exactly as a grey literature source would be judged. Being a preprint or not peer-reviewed is not a reason to exclude it; its quality is appraised in a later step.
              """
            : """
              Evaluate the following grey literature source (a blog post, Q&A thread, code repository, report, thesis or similar) against the reviewer's selection criteria for a multivocal literature review.
              Judge it by its subject against the criteria, exactly as an academic paper would be judged. Being grey literature, informal or not peer-reviewed is not a reason to exclude it; its quality is assessed in a later step.
              """;
        string record = $"""
            - Title: {r.Title}
            - Kind of source: {kind}
            - Published on: {r.Site}
            - By: {(r.Producer.Length > 0 ? r.Producer : "not given")}
            - Date: {(r.Published is DateTime d ? d.ToString("yyyy-MM-dd") : "not given")}
            - Abstract or summary: {(r.Summary.Length > 0 ? r.Summary : "none")}
            """;

        return $$"""
            {{intro}}

            CRITERIA DIRECTIVES (from the reviewer):
            - Inclusion Thresholds: {{inclusion}}
            - Exclusion Thresholds: {{(exclusion.Length > 0 ? exclusion : "none")}}

            {{PromptSafety.ReviewerInputNotice}}

            {{PromptSafety.DataOnlyNotice}}

            SOURCE TARGET DATA:
            {{PromptSafety.Wrap(record, formal ? "academic record metadata and abstract" : "grey source metadata and summary")}}

            {{(secondScreener ? PrismaReviewEngine.ScreeningProcedure(true) : FirstProcedure)}}

            {{PrismaReviewEngine.ScreeningAnswerFormat}}
            """;
    }

    private static readonly Lazy<string>[] Templates = { new(() => Hash(false, false)), new(() => Hash(false, true)), new(() => Hash(true, false)), new(() => Hash(true, true)) };

    public static string TemplateSha256(bool formal, bool secondScreener) => Templates[(formal ? 2 : 0) + (secondScreener ? 1 : 0)].Value;

    public static string Template(bool formal, bool secondScreener)
    {
        string S(string name) => PromptTemplate.Slot(name);
        var record = new GreyRecord(S("id"), S("title"), S("summary"), S("url"), S("producer"), S("site"),
            formal ? MultivocalSearcher.FormalKind : S("kind"), new DateTime(2000, 1, 1), new Dictionary<string, long>());
        return Prompt(record, S("inclusion"), S("exclusion"), secondScreener);
    }

    private static string Hash(bool formal, bool secondScreener) => PromptTemplate.Hash(Template(formal, secondScreener));

    public static async Task<ScreeningAnswer> ScreenGreyAsync(IChatCompletionService chat, GreyRecord r, string inclusion, string exclusion, bool secondScreener)
    {
        string prompt = Prompt(r, inclusion, exclusion, secondScreener);
        var answer = await LlmJson.GetAsync<ScreeningAnswer>(chat, prompt, LlmJson.JsonMode(0.0), ScreeningAnswer.Validate);
        return answer.Normalized();
    }

    private static void Apply(GreyScreening entry, Screened s, Screened? again, GreyRecord record)
    {
        entry.InjectionFlags = s.Flags.Count > 0 ? s.Flags.ToList() : null;
        string? error = s.Error ?? again?.Error;
        if (error != null || s.Answer == null || (again != null && again.Answer == null))
        {
            entry.Decision = "Error";
            entry.Reasoning = $"Not screened: the model call failed ({error}).";
            entry.Uncertain = true;
            return;
        }
        var (first, second) = (s.Answer, again?.Answer);
        bool agree = second == null || first.IsIncluded == second.IsIncluded;
        entry.First = first;
        entry.Second = second;
        entry.FromCache = s.FromCache && (again == null || again.FromCache);
        entry.Decision = agree ? first.Decision : "Included";
        entry.Reasoning = agree
            ? first.Reasoning
            : $"The two independent screenings disagreed (first: {first.Decision}, second: {second!.Decision}), so the source was kept and flagged for the reviewer. First screening: {first.Reasoning}";
        entry.Summary = first.BriefSummary;
        var confidences = new[] { first.Confidence, second?.Confidence };
        entry.Confidence = confidences.Contains("low") ? "low" : confidences.Contains("medium") ? "medium" : first.Confidence ?? second?.Confidence;
        if (record.Summary.Length == 0)
        {
            entry.Confidence = "low";
            entry.Reasoning = "(No summary was available, so this decision rests on the title and site only.) " + entry.Reasoning;
        }
        entry.Uncertain = !agree || entry.Confidence == "low" || PromptSafety.AnyStrong(entry.InjectionFlags);
        entry.ExclusionReason = entry.Decision == "Excluded" ? first.ExclusionReason ?? second?.ExclusionReason ?? ExclusionReasons.Unspecified : null;
    }

    public const int DistinctTitleWords = 6;

    public static string SameSourceKey(GreyRecord r)
    {
        string title = Plain(r.Title);
        if (title.Length == 0) return "";
        return title.Split(' ').Length >= DistinctTitleWords ? title : $"{title}|{Plain(r.Producer)}";
    }

    private static string Plain(string text) =>
        Regex.Replace(text.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ", RegexOptions.None, TimeSpan.FromSeconds(1)).Trim();
}
