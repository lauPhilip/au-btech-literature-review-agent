using System.Collections.Generic;

namespace AuBtechReviewAgent;

// The figures of one pool of a multivocal run (issue #415): the grey sources, or the academic records of the formal
// pool. Counted in code from the run's files by MultivocalRunLog.BuildMetrics, from the same counts as the run view and
// the flow diagram (MultivocalPools.For). The property names are those of the metrics store and must not change.
//
// Kappa is Cohen's κ between the two screenings over KappaBasis: "audit sample" (a run screened from 23 Nov 2026, κ
// over the random audit sample only) or "all sources" (an older run, every source screened twice); null when no source
// was screened twice. Sources screened again for a reason (included, unsure or flagged) are counted as targeted, and
// their agreement is never in κ. Kept is the grey sources at or above the quality threshold, or the academic sources
// appraised with MMAT (all kept). Abstract-only counts academic sources read on their abstract alone. The Table 7
// figures are for the grey pool and the MMAT figures for the formal pool; the other pool has null. RunMetrics keeps a
// multivocal run's pools (null for a systematic run and in older lines) and what ScreeningKappa is computed over: "all
// records" for a systematic run with two screenings, or the pool's basis for a multivocal run.
public class PoolMetrics
{
    public int Identified { get; set; }
    public int DuplicatesRemoved { get; set; }
    public int NoAddressRemoved { get; set; }
    public int DuplicatesAtScreening { get; set; }
    public int NotScreened { get; set; }
    public int Screened { get; set; }
    public int Included { get; set; }
    public int Excluded { get; set; }

    public double? Kappa { get; set; }

    public string? KappaBasis { get; set; }

    public int ScreenedTwice { get; set; }

    public int AuditSample { get; set; }

    public int TargetedSecond { get; set; }

    public int TargetedAgreed { get; set; }

    public int Kept { get; set; }
    public int BelowThreshold { get; set; }
    public int NotAssessed { get; set; }
    public int Extracted { get; set; }
    public int NotExtracted { get; set; }

    public int AbstractOnly { get; set; }

    public int? Table7Scored { get; set; }

    public double? MeanTable7Points { get; set; }

    public int? MmatAppraised { get; set; }

    public int? MmatEmpirical { get; set; }
}

public partial class RunMetrics
{
    public PoolMetrics? GreyPool { get; set; }

    public PoolMetrics? FormalPool { get; set; }

    public string? ScreeningKappaBasis { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<(string Key, PoolMetrics Pool)> Pools
    {
        get
        {
            if (GreyPool != null) yield return ("grey", GreyPool);
            if (FormalPool != null) yield return ("formal", FormalPool);
        }
    }
}
