using System;
using System.Collections.Generic;
using System.Globalization;

namespace AuBtechReviewAgent;

// What the protocol, the method, the limitations and the statement on AI use say about a rapid run's targeted second
// screening (TargetedSecondScreening, decision 0021), written in code from the run's TargetedScreeningRecord, never by the
// model. The protocol states the rule and the kappa fallback before the search, as PRISMA-RR item 1 asks for a planned
// decision point; the method gives the counts, the audit's kappa and whether the fallback ran. A reason with no records
// is left out. Each sentence ends with a space.
public static class TargetedScreeningText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Protocol(string model, string temperature, Guid runId) =>
        $"- Screening by {model} at {temperature} on title, abstract and metadata, following the Cochrane rapid review guidance: every record is screened once, and a second time with an independent prompt when the first screening includes it, is unsure (low or medium confidence, or no abstract) or finds instruction-like text, and when it falls in a random audit sample of {Percent(TargetedSecondScreening.AuditShare)} of the screened records, at least {TargetedSecondScreening.AuditMinimum} (seed {(runId == Guid.Empty ? "taken from the run's id" : TargetedSecondScreening.SeedOf(runId))}). If Cohen's kappa on the audit sample is below {RapidProfile.KappaForSingleScreening.ToString("0.0", Inv)}, every record is screened a second time. Disagreements are settled by a third reading against the criteria and flagged for human attention.";

    public static string Method(TargetedScreeningRecord t, string model, string? secondModel, string temperature)
    {
        string second = MethodsSectionWriter.TwoScreeningModels(model, secondModel)
            ? $"by a second, different language model {MethodsSectionWriter.ModelInBrackets(secondModel!.Trim(), temperature)} with an independent prompt"
            : "with an independent prompt that works through the criteria in a different order";
        var reasons = new List<string>();
        if (t.ForIncluded > 0) reasons.Add($"the {Records(t.ForIncluded)} the first screening included");
        if (t.ForUncertain > 0) reasons.Add($"the {Records(t.ForUncertain)} it was unsure about");
        if (t.ForFlagged > 0) reasons.Add($"the {Records(t.ForFlagged)} whose text held instruction-like phrases");
        reasons.Add($"a random audit sample of {Records(t.Audit)} ({Percent(t.AuditShare)} of the {t.Screened} screened, at least {t.AuditMinimum}, drawn with the seed {t.Seed})");
        string text = $"Following the Cochrane rapid review guidance, each remaining record was screened once by a language model {MethodsSectionWriter.ModelInBrackets(model, temperature)}, using its title, authors, date, venue and abstract as returned by the source, and a second time {second} for {Join(reasons)}. ";
        string threshold = t.KappaThreshold.ToString("0.0", Inv);
        text += t.AuditKappa is not double k
            ? "No record of the audit sample was screened twice, so no kappa could be computed and the other records were screened once. "
            : t.EveryRecordTwice
                ? $"Cohen's kappa on the audit sample was {k.ToString("0.00", Inv)}, below {threshold}, so, as the protocol set out, every record was then screened a second time. "
                : $"Cohen's kappa on the audit sample was {k.ToString("0.00", Inv)}, at least {threshold}, so, as the protocol set out, the other {Records(t.Once)} {(t.Once == 1 ? "was" : "were")} screened once. ";
        if (t.SecondFailed > 0)
            text += $"The second screening failed for {Records(t.SecondFailed)}, which {(t.SecondFailed == 1 ? "stays" : "stay")} screened once. ";
        return text;
    }

    public static string ScreenedBy(TargetedScreeningRecord t, string model) => t.EveryRecordTwice
        ? $"the language model {model}, twice with independent prompts after the audit sample disagreed too often"
        : $"the language model {model}, once, and a second time for {t.ScreenedTwice} of the {t.Screened} records";

    public static string Oversight(TargetedScreeningRecord t, bool thirdReadings) =>
        $"Every record was screened once, and {(t.EveryRecordTwice ? "every record" : $"{t.ScreenedTwice} of {t.Screened}")} a second time by an independent prompt; disagreements were {(thirdReadings ? "settled by a third reading" : "kept")} and flagged" +
        (t.AuditKappa is double k ? $" (Cohen's kappa on the audit sample = {k.ToString("0.00", Inv)}). " : ". ");

    private static string Records(int n) => n == 1 ? "1 record" : $"{n} records";

    private static string Percent(double share) => ((int)Math.Round(share * 100)).ToString(Inv) + "%";

    private static string Join(List<string> parts) =>
        parts.Count == 1 ? parts[0] : string.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[^1];
}
