using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The checks every identified record passes before screening: duplicate, year range, language and cap (issues #562, #1188).
// Rules: copies of one work (same identifier, DOI or normalised title) are one slot, and the copy kept is the best one,
// not the first: a copy inside the years beats one outside them, one with a real abstract beats one without (an empty
// abstract or placeholder text such as "Document Classification: ...", read by PlaceholderAbstract, #1170), then a
// published version beats a preprint, and then the earliest online year wins. A record with no exact copy is matched to
// an earlier record of the same study whose title differs by a word or two (NearDuplicate, #1139), found through the
// authors' family names.
// A work is therefore never lost because one copy carries a wrong issue year, and a copy that takes the place of a
// worse one is kept while the worse one goes to the ledger as a duplicate of it, with its own identifier; earlier
// duplicates are pointed at the new copy, so every removal names the copy that stayed. Only the first search may swap a
// copy for a better one, since later steps have screened what they admitted. Every record lands in exactly one bucket.
// A rapid run (decision 0021, #1429) keeps English records only: a record whose source names another language
// (RecordLanguage) is removed after the year check and counted in OtherLanguage, and one whose source names none is kept
// and counted in LanguageUnknown. A copy removed for its year or its language gives way to a later copy that passes both.
// A living review update removes a record an earlier version screened (ScreenedEarlier, decision 0029) before the years.
public partial class PrismaReviewEngine
{
    private sealed class Slot
    {
        public required AcademicPaper Best { get; set; }
        public required string Source { get; set; }
        public required string Query { get; set; }
        public bool Ineligible { get; set; }

        public void Take(AcademicPaper paper, string source, string query)
        {
            Best = paper;
            Source = source;
            Query = query;
            Ineligible = false;
        }
    }

    private static bool HasRealAbstract(AcademicPaper paper) =>
        !string.IsNullOrWhiteSpace(paper.Abstract) && !PlaceholderAbstract.IsPlaceholder(paper.Abstract);

    private static bool Preferred(AcademicPaper candidate, AcademicPaper current)
    {
        if (HasRealAbstract(candidate) != HasRealAbstract(current)) return HasRealAbstract(candidate);
        if (NearDuplicate.IsPreprint(candidate) != NearDuplicate.IsPreprint(current)) return NearDuplicate.IsPreprint(current);
        int candidateYear = ApaCitationBuilder.ExtractYear(candidate.PublishedDate), currentYear = ApaCitationBuilder.ExtractYear(current.PublishedDate);
        return candidateYear > 0 && (currentYear == 0 || candidateYear < currentYear);
    }

    private static string? SameStudySlot(RunContext ctx, AcademicPaper candidate) =>
        NearDuplicate.Families(candidate.Authors)
            .SelectMany(f => ctx.SeenFamilies.TryGetValue(f, out var slots) ? slots : Enumerable.Empty<string>())
            .Distinct().FirstOrDefault(id => ctx.Slots.TryGetValue(id, out var slot) && NearDuplicate.SameStudy(candidate, slot.Best));

    private static (AcademicPaper Paper, string SourceName) KeptCopy(RunContext ctx, (AcademicPaper Paper, string SourceName) candidate) =>
        ctx.SeenIds.TryGetValue(candidate.Paper.Id, out var slotId) && ctx.Slots.TryGetValue(slotId, out var slot) && !ReferenceEquals(slot.Best, candidate.Paper)
            ? (slot.Best, slot.Source) : candidate;

    private bool Admit(RunContext ctx, AcademicPaper candidate, string sourceName, string queryUsed, int yearFrom, int yearTo, bool capReached, bool allowSwap = false)
    {
        var stats = ctx.State.Stats;
        int candidateYear = ApaCitationBuilder.ExtractYear(candidate.PublishedDate);
        bool inYears = !(yearFrom > 0 && yearTo > 0 && candidateYear > 0 && (candidateYear < yearFrom || candidateYear > yearTo));
        bool englishOnly = RapidProfile.Applies(ctx.Request);
        bool otherLanguage = englishOnly && RecordLanguage.IsOther(candidate.Language);
        bool eligible = inYears && !otherLanguage;
        RemovedRecord Removed(string reason, string? duplicateOf = null) => new(
            candidate.Id, candidate.Title ?? "", sourceName, queryUsed, candidateYear, reason, duplicateOf, Doi.Normalize(candidate.Doi));

        string normalizedTitle = PaperTitle.Normalize(candidate.Title);
        string? doi = Doi.Normalize(candidate.Doi);
        string? slotId =
            ctx.SeenIds.TryGetValue(candidate.Id, out var byId) ? byId
            : doi != null && ctx.SeenDois.TryGetValue(doi, out var byDoi) ? byDoi
            : normalizedTitle.Length > 0 && ctx.SeenTitles.TryGetValue(normalizedTitle, out var byTitle) ? byTitle
            : SameStudySlot(ctx, candidate);
        void See(string id)
        {
            ctx.SeenIds[candidate.Id] = id;
            if (doi != null) ctx.SeenDois[doi] = id;
            if (normalizedTitle.Length > 0) ctx.SeenTitles[normalizedTitle] = id;
            foreach (var family in NearDuplicate.Families(candidate.Authors))
            {
                if (!ctx.SeenFamilies.TryGetValue(family, out var slots)) ctx.SeenFamilies[family] = slots = new HashSet<string>();
                slots.Add(id);
            }
        }

        if (slotId == null)
        {
            See(candidate.Id);
            ctx.Slots[candidate.Id] = new Slot { Best = candidate, Source = sourceName, Query = queryUsed, Ineligible = !eligible };
        }
        else if (ctx.Slots[slotId] is { Ineligible: true } removedForYear && eligible)
        {
            removedForYear.Take(candidate, sourceName, queryUsed);
            See(slotId);
        }
        else
        {
            var slot = ctx.Slots[slotId];
            stats.DuplicatesRemoved++;
            if (!(allowSwap && !slot.Ineligible && eligible && Preferred(candidate, slot.Best)))
            {
                ctx.State.RemovedBeforeScreening.Add(Removed(RemovedRecord.Duplicate, slot.Best.Id));
                return false;
            }
            var old = slot.Best;
            var removed = ctx.State.RemovedBeforeScreening;
            for (int i = 0; i < removed.Count; i++)
                if (removed[i].Reason == RemovedRecord.Duplicate && removed[i].DuplicateOf == old.Id) removed[i] = removed[i] with { DuplicateOf = candidate.Id };
            removed.Add(new RemovedRecord(old.Id, old.Title ?? "", slot.Source, slot.Query, ApaCitationBuilder.ExtractYear(old.PublishedDate),
                RemovedRecord.Duplicate, candidate.Id, Doi.Normalize(old.Doi)));
            slot.Take(candidate, sourceName, queryUsed);
            See(slotId);
            return false;
        }

        if (ScreenedEarlier(ctx, candidate, reason => Removed(reason))) return false;

        if (!inYears)
        {
            stats.OutsideDateRange++;
            ctx.State.RemovedBeforeScreening.Add(Removed(RemovedRecord.OutsideYearRange));
            return false;
        }

        if (otherLanguage)
        {
            stats.OtherLanguage++;
            ctx.State.RemovedBeforeScreening.Add(Removed(RemovedRecord.OtherLanguage));
            return false;
        }

        if (capReached)
        {
            stats.CappedBeyondMaxResults++;
            ctx.State.RemovedBeforeScreening.Add(Removed(RemovedRecord.OverCap));
            return false;
        }
        if (englishOnly && RecordLanguage.Normalize(candidate.Language) == null) stats.LanguageUnknown++;
        return true;
    }
}
