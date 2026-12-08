using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The third reading of a record the two screenings disagree on (#1138, ThirdReading.cs). It is a separate call at
// temperature 0 on the first screening's model, run once both screenings are in, and cached by its own version, the
// fingerprint of its fixed text, the model, the criteria, the subject, the record and both screenings' decisions and
// reasoning. A reading that fails validation twice, or a failed call, settles nothing: the record is kept and flagged
// for a person, as a disagreement was before, and the ledger says so. Cancellation is never swallowed.
public partial class PrismaReviewEngine
{
    private async Task<(ThirdReadingAnswer? Answer, bool FromCache)> ThirdReadingAsync(RunContext ctx, AcademicPaper paper, ScreeningAnswer first, ScreeningAnswer second)
    {
        var r = ctx.Request;
        string subject = SubjectCheck.ReviewSubject(r.ResearchQuestions, r.Query);
        string key = ReviewCache.Key(ThirdReading.Version, ThirdReading.TemplateSha256, Llm.ModelFor("screening"), r.Inclusion, r.Exclusion, subject,
            paper.Title, paper.Abstract, paper.JournalSource, paper.PublishedDate, string.Join(";", paper.Authors ?? new()),
            first.Decision, first.Reasoning, second.Decision, second.Reasoning);
        if (Cache.TryGet<ThirdReadingAnswer>("screening", key, out var cached) && cached != null && ThirdReading.Validate(cached, r.Inclusion, r.Exclusion) == null)
            return (cached.Normalized(), true);

        try
        {
            string prompt = ThirdReading.Prompt(paper, r.Inclusion, r.Exclusion, subject, first, second);
            ThirdReadingAnswer answer;
            using (LlmStage.Begin("screening"))
                answer = (await LlmJson.GetAsync<ThirdReadingAnswer>(ctx.Chat, prompt, JsonMode(0.0), a => ThirdReading.Validate(a, r.Inclusion, r.Exclusion), repairAttempts: 2)).Normalized();
            Cache.Set("screening", key, answer);
            return (answer, false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning("Run {RunId}: the third reading failed for '{Title}': {Message}", ctx.RunId, paper.Title, LogText.Sanitize(ex.Message));
            return (null, false);
        }
    }
}
