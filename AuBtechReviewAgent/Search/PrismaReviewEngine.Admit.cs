using System;
using System.Collections.Generic;

namespace AuBtechReviewAgent;

// The checks every identified record passes before screening: duplicate, year range and cap (issue #562).
// Rules: every identified record lands in exactly one bucket (duplicate, outside the years, over the cap, or candidate),
// so the PRISMA 2020 flow diagram adds up, and every removal goes to the ledger with its reason.
public partial class PrismaReviewEngine
{
    private sealed class Slot
    {
        public required AcademicPaper Best { get; set; }
        public required string Source { get; set; }
        public required string Query { get; set; }
        public bool YearRemoved { get; set; }

        public void Take(AcademicPaper paper, string source, string query)
        {
            Best = paper;
            Source = source;
            Query = query;
            YearRemoved = false;
        }
    }

    private bool Admit(RunContext ctx, AcademicPaper candidate, string sourceName, string queryUsed, int yearFrom, int yearTo, bool capReached)
    {
        var stats = ctx.State.Stats;
        int candidateYear = ApaCitationBuilder.ExtractYear(candidate.PublishedDate);
        RemovedRecord Removed(string reason, string? duplicateOf = null) => new(
            candidate.Id, candidate.Title ?? "", sourceName, queryUsed, candidateYear, reason, duplicateOf, Doi.Normalize(candidate.Doi));

        string normalizedTitle = NormalizeTitle(candidate.Title);
        string? doi = Doi.Normalize(candidate.Doi);
        string? firstSeen =
            ctx.SeenIds.TryGetValue(candidate.Id, out var byId) ? byId
            : doi != null && ctx.SeenDois.TryGetValue(doi, out var byDoi) ? byDoi
            : normalizedTitle.Length > 0 && ctx.SeenTitles.TryGetValue(normalizedTitle, out var byTitle) ? byTitle
            : null;
        if (firstSeen != null)
        {
            stats.DuplicatesRemoved++;
            ctx.State.RemovedBeforeScreening.Add(Removed(RemovedRecord.Duplicate, firstSeen));
            return false;
        }
        ctx.SeenIds[candidate.Id] = candidate.Id;
        if (doi != null) ctx.SeenDois[doi] = candidate.Id;
        if (normalizedTitle.Length > 0) ctx.SeenTitles[normalizedTitle] = candidate.Id;

        if (yearFrom > 0 && yearTo > 0 && candidateYear > 0 && (candidateYear < yearFrom || candidateYear > yearTo))
        {
            stats.OutsideDateRange++;
            ctx.State.RemovedBeforeScreening.Add(Removed(RemovedRecord.OutsideYearRange));
            return false;
        }

        if (capReached)
        {
            stats.CappedBeyondMaxResults++;
            ctx.State.RemovedBeforeScreening.Add(Removed(RemovedRecord.OverCap));
            return false;
        }
        return true;
    }
}
