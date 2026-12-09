using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The multivocal review's counts of its second screenings (MultivocalSecondScreening): Cohen's kappa over a set of
// sources, and the counts (screened twice, targeted, audit sample, audit sample only, screened once) that feed the
// method, the flow diagram, the funnel and the paper. Kappa is computed over the audit sample only; the targeted
// screenings' agreement is counted, never put into kappa. A run screened before the rule had every source screened
// twice, with kappa over all of them.
public static partial class MultivocalSecondScreening
{
    public static double? Kappa(IEnumerable<GreyScreening> sources)
    {
        var pairs = sources.Where(s => s.First != null && s.Second != null).Select(s => (s.First!.IsIncluded, s.Second!.IsIncluded)).ToList();
        return pairs.Count == 0 ? null : Math.Round(ScreeningConfusion.From(pairs).CohensKappa, 3);
    }

    public static SecondScreeningCounts Count(MultivocalScreeningFile file, bool? formal)
    {
        var screened = file.Sources.Where(s => s.Decision is "Included" or "Excluded" && (formal == null || s.Formal == formal)).ToList();
        var twice = screened.Where(s => s.Second != null && s.First != null).ToList();
        var targeted = twice.Where(s => s.SecondReason != null).ToList();
        var audit = twice.Where(s => s.AuditSample).ToList();
        double? kappa = formal == null ? file.Kappa : formal.Value ? file.KappaFormal : file.KappaGrey ?? file.Kappa;
        return new SecondScreeningCounts(
            Targeted: file.AuditSeed != null,
            Screened: screened.Count,
            ScreenedTwice: twice.Count,
            TargetedTotal: targeted.Count,
            TargetedAgreed: targeted.Count(s => s.First!.IsIncluded == s.Second!.IsIncluded),
            ForIncluded: targeted.Count(s => s.SecondReason == TargetedSecondScreening.Included),
            ForUncertain: targeted.Count(s => s.SecondReason == TargetedSecondScreening.Uncertain),
            ForFlagged: targeted.Count(s => s.SecondReason == TargetedSecondScreening.Flagged),
            Audit: audit.Count,
            AuditOnly: audit.Count(s => s.SecondReason == null),
            Kappa: kappa);
    }
}

public sealed record SecondScreeningCounts(bool Targeted, int Screened, int ScreenedTwice, int TargetedTotal, int TargetedAgreed,
    int ForIncluded, int ForUncertain, int ForFlagged, int Audit, int AuditOnly, double? Kappa)
{
    public bool AllTwice => ScreenedTwice == Screened;

    public int Once => Screened - ScreenedTwice;
}
