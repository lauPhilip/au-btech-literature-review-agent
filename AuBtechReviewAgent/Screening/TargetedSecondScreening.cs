using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace AuBtechReviewAgent;

// Which records are screened a second time, in a multivocal run and in a rapid review (approved on 23 Nov 2026 to cut the cost of screening,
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
// computed over the audit sample only; the targeted screenings' agreement is counted, never put into kappa. A run
// screened before the rule, or a pool no larger than the audit minimum, had every source screened twice, with kappa over
// all of them. The multivocal review counts its second screenings in MultivocalSecondScreening.
//
// The rapid review (decision 0021, Cochrane rapid review guidance R8-R9, Garritty et al. 2024) adds one planned fallback:
// when the audit sample's kappa is below the threshold (0.8), every record the first screening decided is screened a
// second time (EveryRecordTwice). A sample on which both screenings gave the same one answer has kappa 1 by the
// ScreeningConfusion rule, so it never triggers the fallback. TargetedScreeningRecord is what a rapid run keeps in its
// ledger: the draw, the reasons, the four cells of the audit's agreement table, its kappa and whether the fallback ran.
public static class TargetedSecondScreening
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

    public static bool EveryRecordTwice(double? auditKappa, double threshold) => auditKappa is double k && k < threshold;
}

public sealed class TargetedScreeningRecord
{
    public string Seed { get; set; } = "";
    public double AuditShare { get; set; } = TargetedSecondScreening.AuditShare;
    public int AuditMinimum { get; set; } = TargetedSecondScreening.AuditMinimum;
    public double KappaThreshold { get; set; }
    public int Screened { get; set; }
    public int ForIncluded { get; set; }
    public int ForUncertain { get; set; }
    public int ForFlagged { get; set; }
    public int Audit { get; set; }
    public int AuditOnly { get; set; }
    public int AuditBothIncluded { get; set; }
    public int AuditBothExcluded { get; set; }
    public int AuditFirstOnly { get; set; }
    public int AuditSecondOnly { get; set; }
    public double? AuditKappa { get; set; }
    public bool EveryRecordTwice { get; set; }
    public int ScreenedTwice { get; set; }
    public int SecondFailed { get; set; }

    [JsonIgnore] public int Targeted => ForIncluded + ForUncertain + ForFlagged;
    [JsonIgnore] public int AuditPairs => AuditBothIncluded + AuditBothExcluded + AuditFirstOnly + AuditSecondOnly;
    [JsonIgnore] public int Once => Screened - ScreenedTwice;

    public void AddAuditPair(bool firstIncluded, bool secondIncluded)
    {
        if (firstIncluded && secondIncluded) AuditBothIncluded++;
        else if (!firstIncluded && !secondIncluded) AuditBothExcluded++;
        else if (firstIncluded) AuditFirstOnly++;
        else AuditSecondOnly++;
        AuditKappa = Math.Round(ScreeningConfusion.From(Pairs()).CohensKappa, 3);
    }

    private IEnumerable<(bool, bool)> Pairs() =>
        Enumerable.Repeat((true, true), AuditBothIncluded).Concat(Enumerable.Repeat((false, false), AuditBothExcluded))
            .Concat(Enumerable.Repeat((true, false), AuditFirstOnly)).Concat(Enumerable.Repeat((false, true), AuditSecondOnly));
}
