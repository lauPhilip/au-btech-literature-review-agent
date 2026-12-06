using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// What the checked editor on a report page shows, worked out from the run's edits (report-edits.json): which texts the
// reader may edit, how many edits are used ("3 of 100 edits used"; an undo does not count), which sentences carry an
// "edited" mark, which edits can be undone (the newest edit in force of each sentence), and the names of the parts of
// the report in plain words. A text is editable only when the browser holds the run's edit key, has the editor switched
// on, and the text is prose the model wrote (ReportEdits.IsEditable); parts written in code never are.
public static class EditView
{
    public static bool CanEdit(bool owner, bool editing, string field) => owner && editing && ReportEdits.IsEditable(field);

    public static int Used(ReportEditLog log) => log.Edits.Count(e => e.Action == ReportEdit.Edited);

    public static string UsedLine(ReportEditLog log) =>
        string.Create(CultureInfo.InvariantCulture, $"{Used(log)} of {PrismaReviewEngine.MaxReportEditsPerRun} edits used");

    public static Dictionary<int, int> EditedIn(ReportEditLog log, string field) => log.Current()
        .Where(c => c.Key.Field == field)
        .ToDictionary(c => c.Key.SentenceIndex, c => c.Value.Number);

    public static HashSet<int> Undoable(ReportEditLog log) => log.Current().Values.Select(e => e.Number).ToHashSet();

    public static string? SentenceOf(PrismaReport report, string field, int index)
    {
        string? text = ReportEdits.FieldText(report, field);
        if (text == null) return null;
        var spans = ReportEdits.SentenceSpans(text);
        return index >= 0 && index < spans.Count ? text.Substring(spans[index].Start, spans[index].Length) : null;
    }

    public static string FieldLabel(PrismaReport report, string field)
    {
        if (field.StartsWith("synthesis-", StringComparison.Ordinal))
        {
            var section = report.SynthesisSections?.FirstOrDefault(s => s.Field == field);
            return section == null || string.IsNullOrWhiteSpace(section.Heading) ? "a theme of the results" : $"the theme \"{section.Heading.Trim()}\"";
        }
        if (field.StartsWith("researchAnswer", StringComparison.Ordinal))
            return $"the answer to research question {field["researchAnswer".Length..]}";
        return field switch
        {
            "rationaleItem" => "the introduction",
            "synthesisResultsItem" => "the overview of the results",
            "discussionItem" => "the discussion",
            "evidenceLimitationsItem" => "the limitations of the evidence",
            "implicationsItem" => "the implications",
            "futureResearchItem" => "future research",
            "conclusionItem" => "the conclusion",
            _ => "the report",
        };
    }

    public static string Summary(IReadOnlyCollection<CitationSupportResult> checks)
    {
        if (checks.Count == 0) return "No citation to check";
        return string.Join(", ", checks.GroupBy(c => CitationView.VerdictLabel(c.Verdict).ToLowerInvariant())
            .Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Count()} {g.Key}")));
    }
}
