using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// The sentences on the blind sample (#1029) for the methods, the statement on AI use (RAISE 4) and AMSTAR 2 item 5,
// written in code from the ledger's BlindSample. They give the sample size, the draw rule and its seed, the agreement
// (raw, Cohen's kappa, PABAK) between the person and the model's final decision, and how the disagreements were settled.
// A run without the option gets no sentence at all, so its paper does not change.
public static class BlindSampleText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static bool Measured(BlindSampleRecord? sample) => sample is { Scored: true };

    public static string? Methods(BlindSampleRecord? sample)
    {
        if (sample == null) return null;
        if (!Measured(sample))
            return $"A blind sample screened by a person was asked for, but it was not completed: {sample.Outcome ?? "no decisions were recorded."}";
        int n = sample.Rows.Count;
        return string.Create(Inv, $"To measure agreement between a person and the model, the person who started the run screened a blind random sample of {n} of the {sample.Eligible} screened records ") +
            $"({sample.DrawRule}; seed {sample.Seed}), from the title, the abstract and the criteria only, without seeing the model's decisions. " +
            $"The person and the model's final decision agreed on {Agreement(sample)}. " + Settlement(sample) +
            "The person's decisions and the settlement of each disagreement are in transparent-process.json (BlindSample).";
    }

    public static string Agreement(BlindSampleRecord sample) =>
        string.Create(Inv, $"{sample.Agreed} of {sample.Rows.Count} records (Cohen's kappa = {sample.Kappa ?? 0:0.00}, PABAK = {sample.Pabak ?? 0:0.00})");

    public static string Settlement(BlindSampleRecord sample)
    {
        int disagreements = sample.Disagreements.Count;
        if (disagreements == 0) return "There were no disagreements to settle. ";
        int changed = BlindScreeningSample.Changed(sample);
        int kept = sample.Rows.Count(r => !r.Agrees && r.ResolvedBy == BlindScreeningSample.ByPerson && r.Resolution == r.Model);
        int open = disagreements - changed - kept;
        string were = disagreements == 1 ? " was" : "s were";
        var parts = new List<string>();
        if (changed > 0) parts.Add($"the person's decision stood for {changed}, which changed the final decision");
        if (kept > 0) parts.Add($"the model's decision stood for {kept}");
        if (open > 0) parts.Add($"{open} {(open == 1 ? "was" : "were")} left unsettled and kept the model's decision");
        return $"The {disagreements} disagreement{were} then shown to the person: {string.Join("; ", parts)}. ";
    }

    public static string? Oversight(BlindSampleRecord? sample) => Measured(sample)
        ? $"As human oversight of screening, a person screened a blind random sample without seeing the model's decisions and agreed with the model on {Agreement(sample!)}; {BlindScreeningSample.Changed(sample!)} final decision(s) changed when the disagreements were settled. "
        : null;

    public static string? Amstar(BlindSampleRecord? sample) => Measured(sample)
        ? $"a person screened a blind random sample of {sample!.Rows.Count} records without seeing the model's decisions and agreed with it on {Agreement(sample)}"
        : null;
}
