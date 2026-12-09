using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The parts of a living review's paper that say which version it is (decision 0029, step L5), all written in code from
// the ledger and living-chain.json, never by the model. PRISMA 2020 item 1 as PRISMA-LSR reads it (Akl et al., 2024)
// asks for "living" and the version in the title, so Title swaps an ending that names the kind of review, such as
// ": a pilot systematic search", for ": a living systematic review (version N)". The version strip under the title
// names this version, the day its search ran, the version it updates and when the next update is due. "Changes in this version" (PRISMA-LSR item L3) follows the abstract: the studies this update added, cited by
// reference number, the studies carried over, and the carried studies removed because Crossref lists them as
// retracted. The version history (item L4) is an appendix table of every version, its start date, its run and its
// manifest's SHA-256, ending with this version, whose hash is in its own archive. Every text is empty or null for a run
// that is not a living review, so other papers do not change.
public sealed record LivingVersionPart(string Version, string Strip, PaperSection Changes);

public static partial class LivingPaperText
{
    [GeneratedRegex(@"\s*[:\u2013\u2014-]\s*(an?\s+)?[^:\u2013\u2014]*\b(systematic|rapid)\s+(literature\s+)?(review|search)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KindEnding();

    public const string KindLabel = "AI-GENERATED LIVING SYSTEMATIC REVIEW";
    public const string ChangesHeading = "Changes in this version";
    public const string HistoryCaption = "Versions of this living review (PRISMA-LSR item L4)";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string? VersionOf(ReviewState? state) =>
        state == null || !LivingProfile.IsLiving(state.Method) ? null
        : state.LivingUpdate?.Version is { Length: > 0 } version ? version : "1";

    public static string Title(string title, string version)
    {
        string kept = KindEnding().Replace((title ?? "").Trim().TrimEnd('.'), "").Trim();
        return $"{kept}: a living systematic review (version {version})";
    }

    public static LivingVersionPart? Part(ReviewState? state, IReadOnlyList<IncludedPaperMetricRow> records)
    {
        if (VersionOf(state) is not { } version) return null;
        return new LivingVersionPart(version, Strip(state!, version), new PaperSection(ChangesHeading, Changes(state!, records)));
    }

    public static string Strip(ReviewState state, string version)
    {
        var started = state.Stats.RunStartedUtc ?? state.Timestamp;
        string updates = state.LivingUpdate is { } update ? $"updates version {update.ParentVersion}" : "first version";
        string due = Day(LivingProfile.NextDue(started, state.Living?.Cadence));
        return $"Version {version} | searched {Day(started)} | {updates} | next update due by {due}";
    }

    public static string Changes(ReviewState state, IReadOnlyList<IncludedPaperMetricRow> records)
    {
        if (state.LivingUpdate is not { } update)
            return "This is the first version of this living review. Each later version adds a section here on the studies it added or removed since the version before it.";
        var screening = state.Phases.Screening;
        var carried = screening.Where(l => l.Origin == PrismaReviewEngine.OriginEarlierVersion).Select(l => l.PaperId).ToHashSet(StringComparer.Ordinal);
        int screenedNew = screening.Count(l => !carried.Contains(l.PaperId));
        var added = records.Where(r => !carried.Contains(r.PaperId)).OrderBy(r => r.ReferenceNumber).ToList();
        var retracted = screening.Where(l => carried.Contains(l.PaperId) && l.ExclusionReason == ExclusionReasons.Retracted).ToList();
        int kept = records.Count - added.Count;

        var sb = new StringBuilder();
        sb.Append(string.Create(Inv, $"This is version {update.Version} of this living review. It updates version {update.ParentVersion}, and its search asked the sources for records from {update.SearchedFromYear} on. "));
        sb.Append(string.Create(Inv, $"{Count(update.ScreenedEarlier, "record found had", "records found had")} been screened in an earlier version and {(update.ScreenedEarlier == 1 ? "was" : "were")} not screened again; {Count(screenedNew, "new record was", "new records were")} screened. "));
        sb.Append(added.Count == 0
            ? "No new study was included. "
            : $"{Count(added.Count, "new study was", "new studies were")} included {string.Join(" ", added.Select(r => $"[{r.ReferenceNumber.ToString(Inv)}]"))}. ");
        sb.Append(string.Create(Inv, $"{Count(kept, "study was", "studies were")} carried over from earlier versions with the decisions and extracted values on file."));
        if (retracted.Count > 0)
            sb.Append(string.Create(Inv, $" {Count(retracted.Count, "study from an earlier version was", "studies from earlier versions were")} removed because Crossref now lists a retraction: ")
                + string.Join("; ", retracted.Select(l => l.Title.Trim().TrimEnd('.'))) + ".");
        return sb.ToString();
    }

    public static string HistoryLatex(ReviewState? state, LivingChain? chain, string label, Func<string, string> escape)
    {
        if (VersionOf(state) is not { } version) return "";
        var sb = new StringBuilder();
        sb.AppendLine(@"\begin{tabularx}{\textwidth}{l l Y Y}");
        sb.Append(PaperLatex.TableHead(HistoryCaption, label, @"\textbf{Version} & \textbf{Started} & \textbf{Run} & \textbf{Manifest SHA-256}"));
        foreach (var link in (chain ?? LivingChain.Empty).Versions)
            sb.AppendLine($"{escape(link.Version)} & {Day(link.StartedUtc)} & {{\\scriptsize\\nolinkurl{{{link.RunId}}}}} & {{\\scriptsize\\nolinkurl{{{link.ManifestSha256}}}}} \\\\ \\addlinespace");
        sb.AppendLine($"{escape(version)} (this) & {Day(state!.Stats.RunStartedUtc ?? state.Timestamp)} & \\textit{{{escape("this run")}}} & \\textit{{{escape("in this archive's manifest")}}} \\\\ \\addlinespace");
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabularx}");
        sb.AppendLine(@"\vspace{2pt}\noindent{\scriptsize " + escape("Written in code from living-chain.json. Each update checked its parent's archive against the hash in this table before reading it, so a changed version breaks the chain.") + @"\par}");
        sb.AppendLine(@"\vspace{10pt}");
        return sb.ToString();
    }

    private static string Day(DateTime utc) => utc.ToString("d MMMM yyyy", Inv);

    private static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n.ToString(Inv)} {many}";
}
