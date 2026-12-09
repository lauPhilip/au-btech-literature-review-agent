using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// The short update note of a quiet living review update (decision 0029, step L5), all written in code from the ledger;
// no model writes any of it. Cochrane's guidance for living reviews separates a search update from a review update:
// a search that finds nothing that changes the review is reported, but does not make a new paper. So a quiet update
// (LivingUpdate.Quiet) gets a minor version and this note in place of a paper: what the search did and found, why no
// trigger for a new version fired, and what comes next. The plan's retirement rule is read here: the review retires
// when its quiet updates in a row reach the number the protocol set, or when its end date has passed, and the note
// says so. Its flow diagram is the update's own (PrismaFlowDiagram); its appendix holds the version history and the
// method compared with the previous version.
public static class LivingNoteText
{
    public const string KindLabel = "AI-GENERATED LIVING SYSTEMATIC REVIEW: UPDATE NOTE";
    public const string SearchHeading = "What this update searched";
    public const string WhyHeading = "Why there is no new version";
    public const string NextHeading = "What comes next";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static bool Retires(ReviewState state)
    {
        if (state.LivingUpdate is not { Quiet: true } update || state.Living is not { } plan) return false;
        var started = state.Stats.RunStartedUtc ?? state.Timestamp;
        return LivingVersion.QuietInARow(update.Version) >= plan.RetireAfterQuietUpdates
            || LivingProfile.EndDateOf(plan) is { } end && end <= started.Date;
    }

    public static string Abstract(ReviewState state)
    {
        var update = state.LivingUpdate!;
        string major = LivingVersion.Major(update.Version);
        return string.Create(Inv, $"This note records an update of this living review that found no reason for a new version. ")
            + string.Create(Inv, $"The search ran on {Day(state)} and asked the sources for records from {update.SearchedFromYear} on. ")
            + NewScreenedText(state) + " "
            + $"No included study was found retracted and the method did not change, so, as the protocol plans, this update gives a short note instead of a new paper. "
            + $"The findings of version {major} stand.";
    }

    public const string TableInNote = "the appendix table lists each part";
    public const string TableInArchive = "the note's main.tex in the run archive lists each part";

    public static IReadOnlyList<PaperSection> Sections(ReviewState state, string flowLatex, string tableWhere = TableInNote)
    {
        var update = state.LivingUpdate!;
        var own = state.Phases.Screening.Where(l => l.Origin != PrismaReviewEngine.OriginEarlierVersion).ToList();
        var reasons = ExclusionReasons.Count(own).Where(g => g.Count > 0).Select(g => $"{g.Label.ToLowerInvariant()} ({g.Count.ToString(Inv)})").ToList();
        string sources = string.Join(", ", state.SearchLogs.Select(l => l.SourceName).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal));
        string searched = string.Create(Inv, $"The update searched {(sources.Length == 0 ? "the protocol's sources" : sources)} with the same search strings as version {update.ParentVersion}, for records from {update.SearchedFromYear} on. ")
            + string.Create(Inv, $"The sources returned {Count(state.Stats.TotalIdentified, "record", "records")}. {Count(update.ScreenedEarlier, "had", "had")} been screened in an earlier version and {(update.ScreenedEarlier == 1 ? "was" : "were")} not screened again. ")
            + (reasons.Count == 0 ? NewScreenedText(state) : $"{NewScreenedText(state).TrimEnd('.')}; the reasons for exclusion were {string.Join(", ", reasons)}.");

        int checkedStudies = state.RetractionCheck?.IncludedAtCheck ?? 0;
        string why = $"The protocol makes a new version when {string.Join(", ", LivingProfile.Triggers.Take(LivingProfile.Triggers.Count - 1))} or {LivingProfile.Triggers[^1]}. None of these happened. "
            + "No new study was included. "
            + (checkedStudies > 0
                ? $"The retraction check asked Crossref about {Count(checkedStudies, "included study", "included studies")} and found none retracted. "
                : "No included study was found retracted. ")
            + $"Each part of the method was the same as in version {update.ParentVersion}; {tableWhere}.";

        int quiet = LivingVersion.QuietInARow(update.Version);
        var plan = state.Living ?? new LivingPlan();
        string next = Retires(state)
            ? (quiet >= plan.RetireAfterQuietUpdates
                ? $"With this update, {Count(quiet, "update", "updates")} in a row {(quiet == 1 ? "has" : "have")} included no new study, the number the protocol set, so the review retires: it will not be searched again. "
                : "The review's end date has passed, so it retires with this update: it will not be searched again. ")
                + $"Version {LivingVersion.Major(update.Version)} is its final paper."
            : $"{Count(quiet, "update", "updates")} in a row {(quiet == 1 ? "has" : "have")} included no new study; the review retires after {Count(plan.RetireAfterQuietUpdates, "such update", "such updates")}. "
                + $"The next update is due by {LivingProfile.NextDue(state.Stats.RunStartedUtc ?? state.Timestamp, plan.Cadence).ToString("d MMMM yyyy", Inv)}.";

        return new List<PaperSection>
        {
            new(SearchHeading, searched, flowLatex),
            new(WhyHeading, why),
            new(NextHeading, next),
        };
    }

    private static string NewScreenedText(ReviewState state) => NewScreened(state) switch
    {
        0 => "No new record was left to screen, so none was included.",
        int n => $"{Count(n, "new record was", "new records were")} screened against the protocol's criteria and none was included.",
    };

    private static int NewScreened(ReviewState state) => state.Phases.Screening.Count(l => l.Origin != PrismaReviewEngine.OriginEarlierVersion);

    private static string Day(ReviewState state) => (state.Stats.RunStartedUtc ?? state.Timestamp).ToString("d MMMM yyyy", Inv);

    private static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n.ToString(Inv)} {many}";
}
