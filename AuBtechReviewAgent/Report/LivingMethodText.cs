using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// A living review's method in its paper (decision 0029, step L5), written in code from the ledgers, never by the model.
// PRISMA-LSR (Akl et al., 2024, BMJ 387:e079183) item L1 asks the methods for the living mode: the planned search
// schedule, the triggers for a new version and the plan for retiring, as the protocol states them (LivingModeText).
// Item L2 asks for the changes to the methods since the last version and whether each was applied to the studies already
// included. Rows compares this version's ledger with the previous version's, item by item: the question, the criteria,
// the sources, the years, the search strings, the screening set-up, the screening prompt's version and the model. A
// changed item that decides eligibility is never applied to earlier decisions, which are kept as they were made, as
// Cochrane's guidance for living reviews advises; a changed search item applies to this update's search only. A value
// the previous version did not record reads "not recorded" and counts as unchanged, so an older parent does not report a
// change it cannot show. Moving the last eligible year up to the update's year is how an update works
// (LivingUpdate.RequestFor), so the table shows it but it is not a change of method. The texts are empty for a run that is not a living review.
// ForUpdate corrects the search and selection text of an update (#1509): its search asked only for records from the
// previous version's search year, so "no date limits" is not true of it, and its screening counts are its own, while
// the review's studies are all versions' together. Other runs keep their text.
public sealed record LivingMethodRow(string Item, string Earlier, string Now, bool Changed, string AppliedToEarlier);

public static class LivingMethodText
{
    public const string Heading = "Living mode";
    public const string ChangesCaption = "Methods compared with the previous version (PRISMA-LSR item L2)";
    public const string NotRecorded = "not recorded";
    public const string KeptAsMade = "No: earlier decisions are kept as they were made";
    public const string NewSearchOnly = "No: it applies to this update's search";

    private const int ShownLength = 140;

    public static string Methods(ReviewState state, ReviewState? earlier)
    {
        if (!LivingProfile.IsLiving(state.Method) || state.Living is not { } plan) return "";
        var started = state.Stats.RunStartedUtc ?? state.Timestamp;
        string due = LivingProfile.NextDue(started, plan.Cadence).ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
        var text = new StringBuilder($"This is a living review (PRISMA-LSR item L1). It is searched again {LivingProfile.EveryOf(plan.Cadence)}, and the next update is due by {due}. ");
        text.Append(LivingModeText.Rules(plan));
        if (state.LivingUpdate is { } update && earlier != null)
            text.Append(' ').Append(ChangesSentence(Rows(earlier, state), update.ParentVersion));
        return text.ToString();
    }

    public const string NoDateLimits = "No date, language or document-type limits were applied.";

    public static (string Search, string Selection) ForUpdate(ReviewState state, string search, string selection)
    {
        if (state.LivingUpdate is not { } update) return (search, selection);
        string year = update.SearchedFromYear.ToString(CultureInfo.InvariantCulture);
        string limit = $"As an update of version {update.ParentVersion}, the search asked the sources only for records from {year} on, the year of the previous version's search; " +
            $"{update.ScreenedEarlier} record{(update.ScreenedEarlier == 1 ? "" : "s")} found that an earlier version had screened {(update.ScreenedEarlier == 1 ? "was" : "were")} not screened again.";
        search = search.Contains(NoDateLimits, StringComparison.Ordinal)
            ? search.Replace(NoDateLimits, "No language or document-type limits were applied. " + limit, StringComparison.Ordinal)
            : $"{search.TrimEnd()} {limit}";
        int total = PrismaFlowCounts.From(state).TotalIncluded;
        selection = $"{selection.TrimEnd()} These screening counts are this update's own; with the {update.CarriedIncluded} {(update.CarriedIncluded == 1 ? "study" : "studies")} " +
            $"carried over from earlier versions, the review includes {total} {(total == 1 ? "study" : "studies")} (see the flow diagram).";
        return (search, selection);
    }

    public static string ChangesSentence(IReadOnlyList<LivingMethodRow> rows, string parentVersion)
    {
        var changed = rows.Where(r => r.Changed).ToList();
        if (changed.Count == 0)
            return $"The methods are the same as in version {parentVersion} (PRISMA-LSR item L2; see the appendix table).";
        string items = string.Join(", ", changed.Select(r => r.Item.ToLowerInvariant()));
        return $"Since version {parentVersion}, {(changed.Count == 1 ? "one part" : $"{changed.Count} parts")} of the method changed: {items} (PRISMA-LSR item L2). " +
            "Decisions made in earlier versions were kept as they were made; only this update's records were screened with the changed method. The appendix table lists each part.";
    }

    public static IReadOnlyList<LivingMethodRow> Rows(ReviewState earlier, ReviewState now) => new List<LivingMethodRow>
    {
        Row("Review question", earlier.SearchQuery, now.SearchQuery, KeptAsMade),
        Row("Objective", earlier.ReviewObjective, now.ReviewObjective, KeptAsMade),
        Row("Research questions", Listed(earlier.ResearchQuestions), Listed(now.ResearchQuestions), KeptAsMade),
        Row("Inclusion criteria", earlier.InclusionCriteria, now.InclusionCriteria, KeptAsMade),
        Row("Exclusion criteria", earlier.ExclusionCriteria, now.ExclusionCriteria, KeptAsMade),
        Row("Sources", Sorted(earlier.SelectedSources), Sorted(now.SelectedSources), NewSearchOnly),
        Row("Search strings", string.Join(" | ", earlier.SearchPerspectives), string.Join(" | ", now.SearchPerspectives), NewSearchOnly),
        YearsRow(earlier, now),
        Row("Second screener", OnOff(earlier.DualScreeningRequested), OnOff(now.DualScreeningRequested), KeptAsMade),
        Row("Citation chaining", OnOff(earlier.CitationChainingRequested), OnOff(now.CitationChainingRequested), NewSearchOnly),
        Row("Screening prompt", earlier.ScreeningPrompt, now.ScreeningPrompt, KeptAsMade),
        Row("Model", earlier.RunSettings?.Model, now.RunSettings?.Model, KeptAsMade),
    };

    public static string Latex(IReadOnlyList<LivingMethodRow> rows, string parentVersion, string label, Func<string, string> escape)
    {
        var sb = new StringBuilder();
        sb.AppendLine(@"\begin{tabularx}{\textwidth}{>{\hsize=0.6\hsize}Y >{\hsize=1.1\hsize}Y >{\hsize=1.1\hsize}Y >{\hsize=1.2\hsize}Y}");
        sb.Append(PaperLatex.TableHead(ChangesCaption, label, $@"\textbf{{Part of the method}} & \textbf{{Version {escape(parentVersion)}}} & \textbf{{This version}} & \textbf{{Applied to earlier studies}}"));
        foreach (var row in rows)
            sb.AppendLine($"{escape(row.Item)} & {escape(row.Earlier)} & {escape(row.Changed || row.Now != row.Earlier ? row.Now : "unchanged")} & {escape(row.Changed ? row.AppliedToEarlier : "--")} \\\\ \\addlinespace");
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabularx}");
        sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize " + escape("Written in code by comparing this version's ledger with the previous version's. A long value is cut short here; both ledgers hold it in full.") + @"\par}");
        sb.AppendLine(@"\vspace{10pt}");
        return sb.ToString();
    }

    private static LivingMethodRow Row(string item, string? earlier, string? now, string applied)
    {
        string before = Shown(earlier), after = Shown(now);
        bool recorded = !string.IsNullOrWhiteSpace(earlier) && !string.IsNullOrWhiteSpace(now);
        bool changed = recorded && !string.Equals(earlier!.Trim(), now!.Trim(), StringComparison.Ordinal);
        return new LivingMethodRow(item, before, after, changed, changed ? applied : "");
    }

    private static string Shown(string? value)
    {
        string text = string.IsNullOrWhiteSpace(value) ? NotRecorded : value.Trim();
        return text.Length <= ShownLength ? text : text[..ShownLength].TrimEnd() + "...";
    }

    private static string Listed(IReadOnlyCollection<string>? items) => items is { Count: > 0 } ? string.Join(" | ", items) : "none";

    private static string Sorted(IEnumerable<string> items) => string.Join(", ", items.OrderBy(s => s, StringComparer.Ordinal));

    private static string Years(ReviewState s) =>
        $"{(s.YearFrom > 0 ? s.YearFrom.ToString(CultureInfo.InvariantCulture) : "any")} to {(s.YearTo > 0 ? s.YearTo.ToString(CultureInfo.InvariantCulture) : "now")}";

    private static LivingMethodRow YearsRow(ReviewState earlier, ReviewState now)
    {
        bool changed = earlier.YearFrom != now.YearFrom || (earlier.YearTo == 0) != (now.YearTo == 0) || now.YearTo != 0 && now.YearTo < earlier.YearTo;
        return new LivingMethodRow("Years eligible", Years(earlier), Years(now), changed, changed ? KeptAsMade : "");
    }

    private static string OnOff(bool on) => on ? "on" : "off";
}
