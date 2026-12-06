using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AuBtechReviewAgent;

// Which sources of a multivocal run are screened a second time (approved on 23 Nov 2026 to cut the cost of screening,
// following the rapid-review practice of single screening with a verified sample). Every source is screened once. A
// second, independent screening is run for (a) every source the first screening included, (b) every first decision with
// low or medium confidence, or none given, or made without a summary, (c) every source whose text holds a strong flag,
// a phrase aimed at the model (PromptSafety.AnyStrong; a weak mention is not enough, #472), and (d) a random audit
// sample of each pool. The reasons are checked in that order. The sample is drawn from every source the first screening
// decided, whatever it decided, so Cohen's kappa on it estimates the model's stability over the whole pool: a sample of
// excluded sources alone would give the first screening one answer only, and kappa would be 0 or undefined by
// construction. The sources it adds beyond (a)-(c) are a share of the first screening's other exclusions, which is the
// saving.
//
// The audit sample is 20% of a pool, rounded up, and at least 10; a smaller pool is screened twice whole. Its seed is
// the first eight characters of the run's id, and the pool's sources are ranked by the SHA-256 of "seed|address" in
// lower-case hex, lowest first, so the rank does not depend on any decision and any tool can repeat the draw. Kappa is
// computed over the audit sample only; the targeted screenings' agreement is counted, never put into kappa. The counts
// of the second screenings (screened twice, targeted, audit sample, audit sample only, screened once) feed the method,
// the flow diagram, the funnel and the paper. A run screened before the rule, or a pool no larger than the audit
// minimum, had every source screened twice, with kappa over all of them.
public static class MultivocalSecondScreening
{
    public const double AuditShare = 0.20;

    public const int AuditMinimum = 10;

    public const string Included = "included", Uncertain = "uncertain", Flagged = "flagged";

    public static string? TargetReason(ScreeningAnswer first, bool hasSummary, bool flagged) =>
        first.IsIncluded ? Included
        : !hasSummary || first.Confidence is not "high" ? Uncertain
        : flagged ? Flagged
        : null;

    public static string SeedOf(Guid runId) => runId.ToString("N")[..8];

    public static int AuditSize(int screened) => Math.Min(screened, Math.Max(AuditMinimum, (screened + 4) / 5));

    public static IReadOnlyList<string> AuditSample(string seed, IEnumerable<string> addresses)
    {
        var list = addresses.Distinct(StringComparer.Ordinal).ToList();
        return list.OrderBy(a => Rank(seed, a), StringComparer.Ordinal).ThenBy(a => a, StringComparer.Ordinal)
            .Take(AuditSize(list.Count)).ToList();
    }

    public static string Rank(string seed, string address) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{seed}|{address}"))).ToLowerInvariant();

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
            ForIncluded: targeted.Count(s => s.SecondReason == Included),
            ForUncertain: targeted.Count(s => s.SecondReason == Uncertain),
            ForFlagged: targeted.Count(s => s.SecondReason == Flagged),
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
