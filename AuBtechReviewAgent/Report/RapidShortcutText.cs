using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The rapid brief's method box, under the heading "How this overview was made" (decision 0021, docs/roadmap/rapid-review.md; the shared
// method box of design/README.md, decision 0028). It holds one short paragraph of counts and the shortcut table: each
// of the six shortcuts the rapid card fixes in code, what this run did, and the bias it may bring, as Cochrane's rapid
// review guidance asks (R24) and PRISMA-RR asks the report to state. Every cell is written in code from the ledger; the
// reviewer's year reason is quoted as data. The box is a soft panel with a hairline, square (decision 0003), and its
// table has three rules and its caption above (booktabs). The box uses \captionof and a plain tabular, because ltablex
// turns tabularx into a longtable, which cannot sit in a minipage. The colours soft and line are defined by the brief's
// layout (PaperLatex.Brief.cs) from design/tokens.json.
public sealed record RapidShortcut(string Shortcut, string ThisRun, string Bias);

public static class RapidShortcutText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public const string Heading = "How this overview was made";
    public const string TableCaption = "Shortcuts of this rapid review and the bias each may bring";

    public static IReadOnlyList<RapidShortcut> Rows(ReviewState state)
    {
        int questions = state.ResearchQuestions.Count(q => !string.IsNullOrWhiteSpace(q));
        int databases = state.SelectedSources.Except(state.UnavailableSources).Count();
        string reason = (state.YearReason ?? "").Trim().TrimEnd('.');
        var s = state.Stats;
        return new List<RapidShortcut>
        {
            new("Narrow scope", questions == 0 ? "One topic, no research questions" : $"One topic, {Plural(questions, "research question")}",
                "Outcomes outside the scope are not reported"),
            new("Time limit", state.YearFrom > 0 && state.YearTo > 0 ? $"{state.YearFrom} to {state.YearTo}" + (reason.Length > 0 ? $": “{reason}”" : "") : "No year range recorded",
                "Older and newer studies are missed"),
            new($"{RapidProfile.Language} only", $"{Plural(s.OtherLanguage, "record")} removed for their language; {Plural(s.LanguageUnknown, "record")} with no language named kept",
                "Studies reported in other languages are missed"),
            new("Fewer records", $"{Plural(databases, "database")}, at most {state.MaxResultsPerSource.ToString(Inv)} records from each",
                "Studies indexed only elsewhere, or ranked lower, are missed"),
            new("No citation chaining or seeds", "Snowballing and most-cited seed studies were off",
                "Studies found only through the references of others are missed"),
            new("Targeted second screening", Screening(state.TargetedScreening),
                "A relevant record may be excluded on one reading; the audit's kappa measures how often"),
        };
    }

    public static string Overview(ReviewState state)
    {
        var s = state.Stats;
        return $"The search found {Plural(s.TotalIdentified, "record")}. After duplicates and the limits below were removed, {Plural(s.Screened, "record")} {(s.Screened == 1 ? "was" : "were")} screened and {Plural(s.Included, "study", "studies")} included. " +
            "Every extracted value has a quote found in its study, every study was appraised with the Mixed Methods Appraisal Tool, and every citation was checked against the study it cites. " +
            "The protocol was written and fingerprinted before the search.";
    }

    public static string Latex(ReviewState state, Func<string, string> escape)
    {
        var sb = new StringBuilder();
        sb.AppendLine(@"\noindent\fcolorbox{line}{soft}{\begin{minipage}{\dimexpr\linewidth-2\fboxsep-2\fboxrule\relax}");
        sb.AppendLine(@"\vspace{4pt}" + PaperLatex.Prose(Overview(state)).TrimEnd() + @"\par\medskip");
        sb.AppendLine(@"{\centering\small\captionof{table}{" + escape(TableCaption) + @"}\label{tab:shortcuts}\par}");
        sb.AppendLine(@"{\small\begin{tabular}{@{}>{\raggedright\arraybackslash}p{0.2\linewidth}>{\raggedright\arraybackslash}p{0.4\linewidth}>{\raggedright\arraybackslash}p{0.33\linewidth}@{}}");
        sb.AppendLine(@"\toprule");
        sb.AppendLine(@"\textbf{Shortcut} & \textbf{This run} & \textbf{Likely bias} \\");
        sb.AppendLine(@"\midrule");
        foreach (var row in Rows(state))
            sb.AppendLine($"{escape(row.Shortcut)} & {escape(row.ThisRun)} & {escape(row.Bias)} \\\\");
        sb.AppendLine(@"\bottomrule");
        sb.AppendLine(@"\end{tabular}\par}");
        sb.AppendLine(@"\vspace{4pt}\end{minipage}}");
        sb.AppendLine(@"\par\bigskip");
        return sb.ToString();
    }

    private static string Screening(TargetedScreeningRecord? t)
    {
        if (t == null) return "Not recorded for this run";
        string text = $"{Plural(t.ScreenedTwice, "record")} of {t.Screened.ToString(Inv)} screened twice; audit sample of {t.Audit.ToString(Inv)}";
        if (t.AuditKappa is double k) text += $", kappa {k.ToString("0.00", Inv)}";
        return t.EveryRecordTwice ? text + $"; below {RapidProfile.KappaForSingleScreening.ToString("0.0", Inv)}, so every record was screened twice" : text;
    }

    private static string Plural(int n, string one, string? many = null) => $"{(n == 0 ? "no" : n.ToString(Inv))} {(n == 1 ? one : many ?? one + "s")}";
}
