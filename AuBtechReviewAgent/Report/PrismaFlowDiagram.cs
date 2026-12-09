using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The PRISMA 2020 flow diagram (identification, screening, retrieval, eligibility, included): the numbers behind it,
// taken from the run ledger, and the TikZ for main.tex. Every identified record must end up in exactly one box; a false
// balance check means the counters disagree. Records found by other methods are counted as citation chaining, split
// into those found by building out from the most-cited included studies (the seeds) and the rest; those lines are
// shared with the multivocal flow diagram. The records the peer-reviewed-only filter removed are shown once, among the
// removals before screening, and the screened count is what the screener judged (#1145). The ledger's Screened still
// counts the filter's removals, as it always has, so old ledgers add up; ScreenedByModel is the paper's screened count.
// FromStats gives the run view's funnel the same boxes from the live counters alone, so the page and the paper agree on
// what was screened (#1264); the per-source and per-reason lists need the ledger (From). Screening exclusions are given by reason when
// the run recorded reasons, and studies included at screening and then excluded because they were retracted are counted
// among the screening exclusions. A rapid run's records removed because their source names another language are a removal
// line of their own, "Not in English", shown only when there are some (#1429).
//
// The tool judges eligibility once, on title and abstract (PRISMA 2020 item 16a), so a study whose full text could not
// be read is kept and read from its abstract, and none is excluded on its full text; the retrieval and eligibility
// boxes say so rather than show an assessment that did not happen. The reasons a full text could not be read come from
// the run's FullTextSources ("none (download failed: 403)"), grouped and counted, the most frequent first, and are
// printed under that box only when they add up to the count. The box is named "Full text not retrieved, so assessed on
// the abstract", not PRISMA's "Reports not retrieved", because those reports are still assessed: a reader would
// otherwise subtract them from the reports assessed (#1169). A study with neither a full text nor an abstract (the
// extraction's "no text") was not read from its abstract either (#1183): in the Kozak rerun 460d00ba one such study was
// counted among "abstract only (n = 7)" where 6 were read from abstracts. NoText counts them; AbstractOnly leaves them
// out, the side box gives them on a line of their own, and the assessed box names them. Source names and exclusion reasons come
// from the run and are escaped as all text is (#538).
//
// A living review update (decision 0029, step L5) follows the PRISMA 2020 flow diagram for updated reviews: the
// records an earlier version screened are a removal line of their own, the boxes count only this update's own records,
// and two more boxes give the studies included in earlier versions (less any now found retracted) and the total over
// all versions. Every other run's diagram is unchanged.
public class PrismaFlowCounts
{
    public List<(string Source, int Count)> IdentifiedBySource { get; set; } = new();
    public int Identified { get; set; }
    public int IdentifiedViaCitations { get; set; }
    public int IdentifiedViaSeedChaining { get; set; }
    public int DuplicatesRemoved { get; set; }
    public int OutsideDateRange { get; set; }
    public int OtherLanguage { get; set; }
    public int CappedBeyondMax { get; set; }
    public int Screened { get; set; }
    public int ScreeningErrors { get; set; }
    public int ExcludedPeerReview { get; set; }
    public int ExcludedAtScreening { get; set; }
    public int ExcludedRetracted { get; set; }
    public List<(string Reason, int Count)> ExcludedByReason { get; set; } = new();
    public int HumanOverrides { get; set; }
    public bool HumanReviewed { get; set; }
    public int Included { get; set; }
    public int FullTextRetrieved { get; set; }
    public int NoText { get; set; }
    public int ScreenedEarlier { get; set; }
    public bool LivingUpdate { get; set; }
    public int EarlierRecords { get; set; }
    public int EarlierIncluded { get; set; }
    public int EarlierRetracted { get; set; }
    public int TotalIncluded => EarlierIncluded - EarlierRetracted + Included;
    public int NotRetrieved => Math.Max(0, Included - FullTextRetrieved);
    public int AbstractOnly => Math.Max(0, NotRetrieved - NoText);

    public static int NoTextOf(ReviewState state) =>
        Math.Min(Math.Max(0, state.Stats.Included - state.Stats.FullTextRetrieved), (state.Extractions ?? new List<StudyExtraction>()).Count(e => e.EvidenceBasis == StudyExtractor.NoText));

    public List<(string Reason, int Count)> NotRetrievedByReason { get; set; } = new();

    public static List<(string Reason, int Count)> NotRetrievedReasons(IEnumerable<string> sources) =>
        sources.Where(v => v.StartsWith("none", StringComparison.Ordinal))
            .Select(v =>
            {
                int open = v.IndexOf('(');
                string inner = open < 0 ? "" : v[(open + 1)..].TrimEnd(')').Trim();
                int colon = inner.IndexOf(':');
                if (colon >= 0) inner = inner[..colon].Trim();
                return inner.Length == 0 ? "No reason recorded" : char.ToUpperInvariant(inner[0]) + inner[1..];
            })
            .GroupBy(r => r).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => (g.Key, g.Count())).ToList();

    public List<string> NotRetrievedLines() =>
        NotRetrievedByReason.Sum(r => r.Count) == NotRetrieved ? NotRetrievedByReason.Select(r => $"{r.Reason} (n = {r.Count})").ToList() : new();

    public bool IsConsistent =>
        Identified == RemovedBeforeScreening + Screened
        && Screened == ExcludedAtScreening + Included;

    public static int ScreenedByModel(ReviewStats s) => Math.Max(0, s.Screened - s.FailedPeerReviewCheck);

    public static PrismaFlowCounts FromStats(ReviewStats s) => new()
    {
        Identified = s.TotalIdentified, IdentifiedViaCitations = s.IdentifiedViaCitations, DuplicatesRemoved = s.DuplicatesRemoved,
        OutsideDateRange = s.OutsideDateRange, OtherLanguage = s.OtherLanguage, CappedBeyondMax = s.CappedBeyondMaxResults, ScreeningErrors = s.ScreeningErrors,
        Screened = ScreenedByModel(s), ExcludedPeerReview = s.FailedPeerReviewCheck, ExcludedAtScreening = s.Excluded,
        Included = s.Included, FullTextRetrieved = s.FullTextRetrieved,
    };

    public int RemovedBeforeScreening => DuplicatesRemoved + ScreenedEarlier + OutsideDateRange + OtherLanguage + CappedBeyondMax + ExcludedPeerReview + ScreeningErrors;

    public static PrismaFlowCounts From(ReviewState state)
    {
        var s = state.Stats;
        var own = state.Phases.Screening.Where(l => l.Origin != PrismaReviewEngine.OriginEarlierVersion).ToList();
        var earlier = state.Phases.Screening.Where(l => l.Origin == PrismaReviewEngine.OriginEarlierVersion).ToList();
        return new PrismaFlowCounts
        {
            IdentifiedBySource = state.SearchLogs
                .Where(l => !l.SourceName.EndsWith("(citation chaining)", StringComparison.Ordinal) && !l.SourceName.EndsWith("(seed chaining)", StringComparison.Ordinal))
                .GroupBy(l => l.SourceName)
                .Select(g => (g.Key, g.Sum(l => l.PapersFound)))
                .ToList(),
            Identified = s.TotalIdentified,
            IdentifiedViaCitations = s.IdentifiedViaCitations,
            IdentifiedViaSeedChaining = s.IdentifiedViaSeedChaining,
            DuplicatesRemoved = s.DuplicatesRemoved,
            OutsideDateRange = s.OutsideDateRange,
            OtherLanguage = s.OtherLanguage,
            CappedBeyondMax = s.CappedBeyondMaxResults,
            Screened = PrismaFlowCounts.ScreenedByModel(s),
            ScreeningErrors = s.ScreeningErrors,
            ExcludedPeerReview = s.FailedPeerReviewCheck,
            ExcludedAtScreening = s.Excluded,
            ExcludedByReason = ExclusionReasons.Count(own)
                .Where(g => g.Key != ExclusionReasons.NotPeerReviewed && g.Key != ExclusionReasons.Unspecified && g.Key != ExclusionReasons.Retracted)
                .Select(g => (g.Label, g.Count))
                .ToList(),
            ExcludedRetracted = own.Count(l => l.Decision == "Excluded" && l.ExclusionReason == ExclusionReasons.Retracted),
            HumanOverrides = s.HumanOverrides,
            HumanReviewed = s.HumanReviewed > 0,
            Included = s.Included,
            FullTextRetrieved = s.FullTextRetrieved,
            NoText = NoTextOf(state),
            NotRetrievedByReason = NotRetrievedReasons(state.FullTextSources.Values),
            LivingUpdate = state.LivingUpdate != null,
            ScreenedEarlier = state.LivingUpdate?.ScreenedEarlier ?? 0,
            EarlierRecords = earlier.Count,
            EarlierIncluded = state.LivingUpdate?.CarriedIncluded ?? 0,
            EarlierRetracted = Math.Max(0, (state.LivingUpdate?.CarriedIncluded ?? 0) - earlier.Count(l => l.Decision == "Included")),
        };
    }
}

public static class PrismaFlowDiagram
{
    public const string NotRetrievedBox = "Full text not retrieved, so assessed on the abstract";

    public static string ToTikz(PrismaFlowCounts c)
    {
        string Box(string name, string position, string text) =>
            $"\\node[flowbox{position}] ({name}) {{{text}}};";

        string sources = c.IdentifiedBySource.Count == 0
            ? ""
            : "\\\\ " + string.Join("\\\\ ", c.IdentifiedBySource.Select(x => $"{Escape(x.Source)} (n = {x.Count})"));
        sources += OtherMethods(c.IdentifiedViaCitations, c.IdentifiedViaSeedChaining);

        var removed = new List<string> { $"Duplicates (n = {c.DuplicatesRemoved})" };
        if (c.LivingUpdate) removed.Add($"Screened in an earlier version (n = {c.ScreenedEarlier})");
        if (c.OutsideDateRange > 0) removed.Add($"Outside year range (n = {c.OutsideDateRange})");
        if (c.OtherLanguage > 0) removed.Add($"Not in English (n = {c.OtherLanguage})");
        if (c.CappedBeyondMax > 0) removed.Add($"Over per-source cap (n = {c.CappedBeyondMax})");
        if (c.ExcludedPeerReview > 0) removed.Add($"Not peer reviewed (n = {c.ExcludedPeerReview})");
        if (c.ScreeningErrors > 0) removed.Add($"Screening failed (n = {c.ScreeningErrors})");

        var excluded = new List<string>();
        excluded.Add($"Did not meet criteria (n = {c.ExcludedAtScreening - c.ExcludedRetracted})");
        foreach (var (reason, count) in c.ExcludedByReason)
            excluded.Add($"\\quad {Escape(reason)} (n = {count})");
        if (c.ExcludedRetracted > 0) excluded.Add($"Retracted (n = {c.ExcludedRetracted})");
        if (c.HumanReviewed) excluded.Add($"Decisions changed by reviewer: {c.HumanOverrides}");

        var sb = new StringBuilder();
        sb.AppendLine(@"\begin{tikzpicture}[node distance=0.55cm and 0.9cm, font=\scriptsize,");
        sb.AppendLine(@"  flowbox/.style={draw, align=center, text width=5.2cm, inner sep=4pt, fill=white},");
        sb.AppendLine(@"  sidebox/.style={draw, align=left, text width=4.6cm, inner sep=4pt, fill=black!3},");
        sb.AppendLine(@"  arrow/.style={-{Stealth[length=2mm]}}]");
        sb.AppendLine(Box("id", "", $"Records identified{(c.IdentifiedViaCitations > 0 ? "" : " from databases")} (n = {c.Identified}){sources}"));
        sb.AppendLine($"\\node[sidebox, right=of id] (removed) {{Records removed before screening:\\\\ {string.Join("\\\\ ", removed)}}};");
        sb.AppendLine(Box("screened", ", below=of id", $"Records screened (n = {c.Screened})"));
        sb.AppendLine($"\\node[sidebox, right=of screened] (excluded) {{Records excluded:\\\\ {string.Join("\\\\ ", excluded)}}};");
        sb.AppendLine(Box("sought", ", below=of screened", $"Reports sought for retrieval (n = {c.Included})"));
        var notRetrieved = c.NotRetrievedLines().Select(Escape).ToList();
        string reasons = notRetrieved.Count == 0 ? "" : ":\\\\ " + string.Join("\\\\ ", notRetrieved);
        sb.AppendLine($"\\node[sidebox, right=of sought] (notretrieved) {{{NotRetrievedBox} (n = {c.AbstractOnly}){(c.NoText > 0 ? $"\\\\ No abstract either, so nothing was read (n = {c.NoText})" : "")}{reasons}}};");
        sb.AppendLine(Box("assessed", ", below=of sought", $"Reports assessed for eligibility (n = {c.Included})\\\\ on title and abstract at screening; full text used (n = {c.FullTextRetrieved}); abstract only (n = {c.AbstractOnly}){(c.NoText > 0 ? $"; no text (n = {c.NoText})" : "")}"));
        sb.AppendLine($"\\node[sidebox, right=of assessed] (reportsexcluded) {{Reports excluded (n = 0):\\\\ the tool does not exclude a study on its full text}};");
        sb.AppendLine(Box("included", ", below=of assessed", c.LivingUpdate
            ? $"New studies included in this update (n = {c.Included})\\\\ Reports of new studies (n = {c.Included})"
            : $"Studies included in review (n = {c.Included})\\\\ Reports of included studies (n = {c.Included})"));
        if (c.LivingUpdate)
        {
            sb.AppendLine($"\\node[sidebox, right=of included] (earlier) {{Studies included in earlier versions (n = {c.EarlierIncluded})\\\\ Records screened in earlier versions (n = {c.EarlierRecords}){(c.EarlierRetracted > 0 ? $"\\\\ Now found retracted, so removed (n = {c.EarlierRetracted})" : "")}}};");
            sb.AppendLine(Box("total", ", below=of included", $"Total studies included in review (n = {c.TotalIncluded})"));
            sb.AppendLine(@"\draw[arrow] (included) -- (total);");
            sb.AppendLine(@"\draw[arrow] (earlier) |- (total);");
        }
        sb.AppendLine(@"\draw[arrow] (id) -- (screened);");
        sb.AppendLine(@"\draw[arrow] (screened) -- (sought);");
        sb.AppendLine(@"\draw[arrow] (sought) -- (assessed);");
        sb.AppendLine(@"\draw[arrow] (assessed) -- (included);");
        sb.AppendLine(@"\draw[arrow] (id) -- (removed);");
        sb.AppendLine(@"\draw[arrow] (screened) -- (excluded);");
        sb.AppendLine(@"\draw[arrow] (sought) -- (notretrieved);");
        sb.AppendLine(@"\draw[arrow] (assessed) -- (reportsexcluded);");
        sb.AppendLine(@"\end{tikzpicture}");
        return sb.ToString();
    }

    public static string OtherMethods(int viaCitations, int viaSeeds)
    {
        if (viaCitations <= 0) return "";
        if (viaSeeds <= 0) return $"\\\\ Other methods: citation chaining (n = {viaCitations})";
        string lines = $"\\\\ Other methods: citation chaining from the most-cited included studies (n = {viaSeeds})";
        int other = viaCitations - viaSeeds;
        return other > 0 ? lines + $"\\\\ Other methods: citation chaining from the other included studies (n = {other})" : lines;
    }

    private static string Escape(string s) => PaperLatex.Escape(s);
}
