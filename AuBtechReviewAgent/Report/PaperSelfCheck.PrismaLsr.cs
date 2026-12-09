using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// A living review's extra self-check rows (decision 0029, step L5): one row for each of the four PRISMA-LSR items
// (PrismaLsrChecklist), so a missing item shows on the paper page like any other fault. A reported item passes, and so
// does an item that does not apply to a first version. The authors of each version (L4) are a note: worth a look before
// the paper is shared. An item the paper should report from its own record but does not is a fault. The rows follow the
// thirteen checks every paper gets, and only a living run has them.
public static partial class PaperSelfCheck
{
    private static readonly Dictionary<string, string> PrismaLsrExplanations = new()
    {
        ["L1"] = "PRISMA-LSR asks the methods to give the living mode: how often the review is searched again, what makes a new version and when it retires.",
        ["L2"] = "PRISMA-LSR asks which parts of the method changed since the last version, and whether each change was applied to the studies already included.",
        ["L3"] = "PRISMA-LSR asks which studies this version added, which changed eligibility and which other results changed.",
        ["L4"] = "PRISMA-LSR asks for the authors of each version and their roles.",
    };

    internal static IEnumerable<PaperCheck> PrismaLsrChecks(IEnumerable<ChecklistRow> rows) => rows.Select(row => new PaperCheck
    {
        Id = "prisma-lsr-" + row.Item.ToLowerInvariant(),
        Title = "PRISMA-LSR " + row.Item + ": " + row.Topic,
        Outcome = row.Status switch
        {
            ChecklistStatus.Reported or ChecklistStatus.NotApplicable => CheckOutcome.Pass,
            ChecklistStatus.Authors => CheckOutcome.Note,
            _ => CheckOutcome.Fault,
        },
        Summary = Sentence(PrismaChecklist.StatusText(row)),
        Explanation = PrismaLsrExplanations.GetValueOrDefault(row.Item, ""),
        Evidence = row.Status is ChecklistStatus.Reported or ChecklistStatus.NotApplicable ? new()
            : new() { new CheckEvidence("PRISMA-LSR " + row.Item, "", row.Where, Sentence(row.Reason)) },
    });
}
