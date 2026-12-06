using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The grounding check, the heart of TraceableAI, shared by every kind of review. Every cited sentence of a text is checked
// against the source it cites (a paper, or the text of any other source): the model must give a verdict and a verbatim
// quote, and the quote is looked up in the source's text in code. Sentences whose citation is rejected are repaired and
// checked again; a second pass rewrites what is still partly supported and removes what is still not supported, and every
// repaired paragraph is read for sense (RepairSense). The check does not know which kind of review it serves: a module
// passes its text, its numbered sources and how to name the review. GroundingOptions also sets how many sources are
// checked at once, the second check, the repair, the sense check and the cache of answers (none by default).
//
// GroundingResult holds the checked text, every verdict, the counts before the repair, the repair log, the citations the
// second pass removed (no longer among the checks, so counted on their own) and the counts after each step
// (CitationCheckSteps). The callbacks of CheckAndRepairAsync are told how many citations will be checked, how far each
// pass has come and how many go to the repair. RecheckAsync checks one citation again on request after the run, with more
// excerpts and the second check always on, and returns null when the model gave no answer. CheckEditAsync checks a
// sentence the reviewer edited after the run, one call per cited source on the fast stage of the first check, with no
// second check and no repair, since the reviewer's text is kept as written and only marked; the sentence is wrapped as
// data in the prompt.
public sealed record GroundingOptions(
    int Parallelism = 1,
    bool SecondCheck = true,
    bool Repair = true,
    string Review = CitationRepairer.DefaultReview,
    CheckCache? Cache = null,
    bool SenseCheck = true);

public sealed record GroundingResult(
    List<(string Field, string Text)> Fields,
    List<CitationSupportResult> Checks,
    CitationSupportSummary BeforeRepair,
    List<CitationRepair> Repairs,
    List<RemovedCitation> Removed,
    List<RepairSenseCheck>? Sense = null,
    CitationCheckSteps? Steps = null);

public static class Grounding
{
    public static async Task<GroundingResult> CheckAndRepairAsync(
        IChatCompletionService chat,
        List<(string Field, string Text)> fields,
        IReadOnlyList<ReferencedPaper> sources,
        IReadOnlyDictionary<int, IReadOnlyList<string>> verifiedQuotes,
        int referenceCount,
        GroundingOptions options,
        Action<int>? checking = null,
        Action<bool, int, int>? checkProgress = null,
        Action<int>? repairing = null)
    {
        var original = fields;
        var cited = fields.SelectMany(f => CitationSupportChecker.ExtractCitedSentences(f.Text, f.Field)).ToList();
        checking?.Invoke(cited.Sum(c => c.References.Count));

        List<CitationSupportResult> checks;
        using (LlmStage.Begin("citation-check"))
            checks = await CitationSupportChecker.CheckAsync(chat, cited, sources, verifiedFindings: verifiedQuotes,
                parallelism: options.Parallelism, secondCheck: options.SecondCheck, progress: checkProgress, review: options.Review, cache: options.Cache);
        var beforeRepair = CitationSupportSummary.From(checks);
        var steps = CitationCheckSteps.AfterChecks(checks);
        int afterSecondPass = checks.Count;
        bool repaired = false;

        var repairs = new List<CitationRepair>();
        var removed = new List<RemovedCitation>();
        if (options.Repair && checks.Any(CitationRepairer.NeedsRepair))
        {
            repaired = true;
            repairing?.Invoke(checks.Count(CitationRepairer.NeedsRepair));
            using (LlmStage.Begin("citation-repair"))
                (fields, checks, repairs) = await CitationRepairer.RepairAsync(chat, fields, checks, sources, verifiedQuotes, referenceCount,
                    options.Parallelism, options.SecondCheck, options.Review, cache: options.Cache);
            afterSecondPass = checks.Count;
            if (checks.Any(CitationRepairer.NeedsRepair))
            {
                repairing?.Invoke(checks.Count(CitationRepairer.NeedsRepair));
                SecondPassResult second;
                using (LlmStage.Begin("citation-repair"))
                    second = await CitationRepairer.SecondPassAsync(chat, fields, checks, sources, verifiedQuotes, referenceCount,
                        options.Parallelism, options.SecondCheck, options.Review, options.Cache);
                (fields, checks, removed) = (second.Fields, second.Results, second.Removed);
                repairs.AddRange(second.Repairs);
                afterSecondPass = checks.Count;
            }
        }
        var sense = new List<RepairSenseCheck>();
        if (options.Repair && options.SenseCheck && repairs.Count > 0)
            (fields, checks, sense) = await RepairSense.CheckAsync(chat, original, fields, checks, repairs, sources, verifiedQuotes, options);
        return new GroundingResult(fields, checks, beforeRepair, repairs, removed, sense,
            steps.WithRepair(repaired, afterSecondPass, checks.Count, repairs, removed.Count));
    }

    public static async Task<CitationSupportResult?> RecheckAsync(
        IChatCompletionService chat,
        CitedSentence sentence,
        ReferencedPaper source,
        IReadOnlyDictionary<int, IReadOnlyList<string>> verifiedQuotes,
        string review = CitationRepairer.DefaultReview)
    {
        List<CitationSupportResult> result;
        using (LlmStage.Begin("citation-recheck"))
            result = await CitationSupportChecker.CheckAsync(chat, new[] { sentence }, new[] { source },
                excerptsPerReference: 8, verifiedFindings: verifiedQuotes, parallelism: 1, secondCheck: true, review: review);
        return result.FirstOrDefault();
    }

    public static async Task<List<CitationSupportResult>> CheckEditAsync(
        IChatCompletionService chat,
        CitedSentence sentence,
        IReadOnlyList<ReferencedPaper> sources,
        IReadOnlyDictionary<int, IReadOnlyList<string>> verifiedQuotes,
        string review = CitationRepairer.DefaultReview)
    {
        using (LlmStage.Begin("citation-check"))
            return await CitationSupportChecker.CheckAsync(chat, new[] { sentence }, sources, verifiedFindings: verifiedQuotes,
                parallelism: 1, secondCheck: false, review: review, reviewerText: true);
    }
}
