using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The rapid brief's extra self-check rows (#1443): one row for each of the six PRISMA-RR items (PrismaRrChecklist), so a
// missing item shows on the paper page like any other fault. A reported item passes. An item left to the authors, and
// the knowledge users (RR3, in part reported when the reviewer said who the overview is for, #1460), are notes: worth a look before the brief is shared, and the
// brief says so. An item the brief should report from its own record but does not (no screening record, no shortcut
// table) is a fault. The rows follow the thirteen checks every paper gets, and only a rapid run has them.
public static partial class PaperSelfCheck
{
    private static readonly HashSet<string> ToolNeverAsks = new() { "RR3" };

    private static readonly Dictionary<string, string> PrismaRrExplanations = new()
    {
        ["RR1"] = "PRISMA-RR asks a rapid review to say which decisions it planned to make while running, to keep to its time, and which it made.",
        ["RR2"] = "PRISMA-RR asks a rapid review to name each step in which it differs from a systematic review, not to say only that it is rapid.",
        ["RR3"] = "PRISMA-RR asks which knowledge users, such as policymakers or practitioners, took part, at which stages and how.",
        ["RR4"] = "PRISMA-RR asks for the authors and a contact for the corresponding author or the organisation.",
        ["RR5"] = "PRISMA-RR asks the brief to thank those who helped but are not authors.",
        ["RR6"] = "PRISMA-RR asks whether the brief was peer reviewed, and by whom.",
    };

    internal static IEnumerable<PaperCheck> PrismaRrChecks(IEnumerable<ChecklistRow> rows) => rows.Select(row => new PaperCheck
    {
        Id = "prisma-rr-" + row.Item.ToLowerInvariant(),
        Title = "PRISMA-RR " + row.Item[2..] + ": " + row.Topic,
        Outcome = row.Status switch
        {
            ChecklistStatus.Reported or ChecklistStatus.NotApplicable => CheckOutcome.Pass,
            ChecklistStatus.Authors => CheckOutcome.Note,
            _ => ToolNeverAsks.Contains(row.Item) ? CheckOutcome.Note : CheckOutcome.Fault,
        },
        Summary = Sentence(PrismaChecklist.StatusText(row)),
        Explanation = PrismaRrExplanations.GetValueOrDefault(row.Item, ""),
        Evidence = row.Status == ChecklistStatus.Reported ? new()
            : new() { new CheckEvidence("PRISMA-RR " + row.Item[2..], "", row.Where, Sentence(row.Reason)) },
    });

    private static string Sentence(string text) => text.Length == 0 ? "" : char.ToUpperInvariant(text[0]) + text[1..].TrimEnd('.') + ".";
}
