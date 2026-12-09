using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace AuBtechReviewAgent;

// The blind sample (#1029): a person screens a random sample of the records without seeing the model's decisions, so the
// paper can report real agreement between a person and the model (Dagher and Khan 2025; Møller and Myles 2016; Randles
// and Finnegan 2023). The sample is 20 % of the records the model screened against the criteria, rounded up, at least 10
// and at most 40; a smaller pool is sampled whole. Records removed by the peer-review filter were never screened against
// the criteria and are left out. The draw is the multivocal audit's: the seed is the first eight characters of the run's
// id, and the records are ranked by the SHA-256 of "seed|paper id", lowest first, so any tool can repeat it. The panel
// gets only BlindSampleItem (id, title, abstract) until the person has decided every record. Agreement (raw, Cohen's
// kappa, PABAK) is computed here between the person and the model's final decision; then each disagreement is shown and
// may be settled by the person, and a changed decision moves the PRISMA counters as the human check does. Everything is
// written to the ledger as BlindSample.
public sealed record BlindSampleItem(string PaperId, string Title, string? Abstract);

public sealed record BlindSampleRow(string PaperId, string Human, string? HumanReason, string Model, string? Resolution = null, string? ResolvedBy = null, string? Note = null)
{
    [JsonIgnore] public bool Agrees => Human == Model;
}

public sealed class BlindSampleRecord
{
    public string Seed { get; set; } = "";
    public string DrawRule { get; set; } = BlindScreeningSample.DrawRule;
    public int Eligible { get; set; }
    public List<string> PaperIds { get; set; } = new();
    public List<BlindSampleRow> Rows { get; set; } = new();
    public int Agreed { get; set; }
    public double? Kappa { get; set; }
    public double? Pabak { get; set; }
    public bool Resolved { get; set; }
    public string? Outcome { get; set; }

    [JsonIgnore] public bool Scored => Rows.Count > 0;
    [JsonIgnore] public IReadOnlyList<BlindSampleRow> Disagreements => Rows.Where(r => !r.Agrees).ToList();
}

public static class BlindScreeningSample
{
    public const double Share = 0.20;
    public const int Minimum = 10, Maximum = 40;
    public const string ByPerson = "the person who started the run", Kept = "nobody; the model's decision was kept";
    public const string DrawRule = "20% of the screened records, rounded up, at least 10 and at most 40, taken in the order of the SHA-256 hash of the seed and the record id joined by a vertical bar, lowest first";

    public static int Size(int eligible) => Math.Min(eligible, Math.Clamp((int)Math.Ceiling(eligible * Share - 1e-9), Minimum, Maximum));

    public static bool Eligible(ScreeningLog log) =>
        log.Decision is "Included" or "Excluded" && log.ExclusionReason != ExclusionReasons.NotPeerReviewed &&
        !(log.BriefSummary == "N/A" && log.Reasoning.StartsWith("Excluded during post-retrieval pre-screening", StringComparison.Ordinal));

    public static BlindSampleRecord Draw(Guid runId, IEnumerable<ScreeningLog> logs)
    {
        string seed = MultivocalSecondScreening.SeedOf(runId);
        var ids = logs.Where(Eligible).Select(l => l.PaperId).Distinct(StringComparer.Ordinal).ToList();
        var drawn = ids.OrderBy(id => MultivocalSecondScreening.Rank(seed, id), StringComparer.Ordinal).ThenBy(id => id, StringComparer.Ordinal)
            .Take(Size(ids.Count)).ToList();
        return new BlindSampleRecord { Seed = seed, Eligible = ids.Count, PaperIds = drawn };
    }

    public static IReadOnlyList<BlindSampleItem> Items(BlindSampleRecord sample, IEnumerable<ScreeningLog> logs)
    {
        var byId = logs.GroupBy(l => l.PaperId).ToDictionary(g => g.Key, g => g.First());
        return sample.PaperIds.Where(byId.ContainsKey).Select(id => new BlindSampleItem(id, byId[id].Title, byId[id].Abstract)).ToList();
    }

    public static void Score(BlindSampleRecord sample, IReadOnlyList<ScreeningLog> logs, IReadOnlyList<ScreeningOverride> decisions)
    {
        var drawn = sample.PaperIds.ToHashSet(StringComparer.Ordinal);
        var byId = logs.GroupBy(l => l.PaperId).ToDictionary(g => g.Key, g => g.First());
        var human = decisions.Where(d => drawn.Contains(d.PaperId) && d.Decision is "Included" or "Excluded" && byId.ContainsKey(d.PaperId))
            .GroupBy(d => d.PaperId).ToDictionary(g => g.Key, g => g.Last());
        sample.Rows = sample.PaperIds.Where(human.ContainsKey).Select(id => new BlindSampleRow(id, human[id].Decision,
            human[id].Decision == "Excluded" ? ReasonOf(human[id].Note) : null, byId[id].Decision)).ToList();
        sample.Agreed = sample.Rows.Count(r => r.Agrees);
        if (sample.Rows.Count == 0) { sample.Kappa = sample.Pabak = null; return; }
        var confusion = ScreeningConfusion.From(sample.Rows.Select(r => (r.Human == "Included", r.Model == "Included")));
        sample.Kappa = Math.Round(confusion.CohensKappa, 3);
        sample.Pabak = Math.Round(confusion.Pabak, 3);
    }

    public static void Resolve(ReviewState state, BlindSampleRecord sample, IReadOnlyList<ScreeningOverride>? resolutions)
    {
        var chosen = (resolutions ?? Array.Empty<ScreeningOverride>()).Where(d => d.Decision is "Included" or "Excluded")
            .GroupBy(d => d.PaperId).ToDictionary(g => g.Key, g => g.Last());
        for (int r = 0; r < sample.Rows.Count; r++)
        {
            var row = sample.Rows[r];
            if (row.Agrees) continue;
            if (!chosen.TryGetValue(row.PaperId, out var d)) { sample.Rows[r] = row with { Resolution = row.Model, ResolvedBy = Kept }; continue; }
            string? note = string.IsNullOrWhiteSpace(d.Note) ? null : d.Note.Trim();
            sample.Rows[r] = row with { Resolution = d.Decision, ResolvedBy = ByPerson, Note = note };
            int index = state.Phases.Screening.FindIndex(l => l.PaperId == row.PaperId);
            if (index >= 0) PrismaReviewEngine.ChangeDecision(state, index, d.Decision, note ?? "Settled after the blind sample.");
        }
        sample.Resolved = true;
    }

    public static int Changed(BlindSampleRecord sample) => sample.Rows.Count(r => r.Resolution != null && r.Resolution != r.Model);

    private static string ReasonOf(string? key) =>
        key != null && ExclusionReasons.ModelKeys.Contains(key.Trim()) ? key.Trim() : ExclusionReasons.Unspecified;
}
