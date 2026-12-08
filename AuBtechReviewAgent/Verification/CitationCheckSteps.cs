using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The citation check as one sequence of counts, in the order the steps ran (issue #679): the first check, the second check
// on what was not fully supported, the repair and the removal of what was still not supported, and what is left. The
// counts are taken from the checks as they stood after each step, so they add up: the citations first checked, less those
// dropped, removed or left out by a rewrite, are the citations in the final text. They are written to citation-audit.json
// (CheckSteps), and the methods text and the paper's self-check read them from there.
//
// The first check counts one citation per cited sentence and reference. Drops (the references flagged in first-pass
// repairs with the action drop_citation or delete) and removals (the second pass's RemovedCitations) are counted from
// those records, not from the change in the count of citations. What else left the text is a rewrite that did not keep
// its reference (LeftOutByRewrite), which is in neither list of citation-audit.json; LostInSenseCheck is what the sense
// check of the repaired paragraphs lost (none in practice). Paragraph writes the paragraph of the methods that reports the
// check, every number of it in citation-audit.json, and ends on the summary of the final checks.
//
// The second check's counts add up (#1162): of the citations it went over, it raised some to supported, some only to
// partly supported (SecondRaisedToPartial) and left the rest unchanged; those still below supported, with any the second
// check could not judge (ToRepairUnjudged), are the citations that went to the repair, and the sentence says so when the
// parts make the whole. An audit written before #1162 has no SecondRaisedToPartial, and keeps the older sentence.
//
// One source for the first-pass counts (#1187): FirstSummary gives the first check's verdicts as the summary that
// citation-audit.json stores as InitialSupportSummary, so the summary and CheckSteps cannot disagree. When some citations
// that were not fully supported got no second check (an abstract that does not mention the claim, or no text), the
// second check's sentence says how many of them it went over, so its count is not read as all of them.
public sealed record CitationCheckSteps
{
    public int FirstChecked { get; init; }
    public int FirstSupported { get; init; }
    public int FirstPartiallySupported { get; init; }
    public int FirstNotSupported { get; init; }
    public int FirstInsufficientEvidence { get; init; }
    public int FirstUnverifiable { get; init; }

    public int SecondChecked { get; init; }
    public int SecondRaised { get; init; }
    public int? SecondRaisedToPartial { get; init; }
    public int ToRepairUnjudged { get; init; }

    public int ToRepair { get; init; }
    public bool RepairRan { get; init; }

    public int Rewritten { get; init; }
    public int Dropped { get; init; }
    public int Removed { get; init; }

    public int LeftOutByRewrite { get; init; }

    public int LostInSenseCheck { get; init; }

    public int FinalChecked { get; init; }

    public static CitationCheckSteps AfterChecks(IReadOnlyCollection<CitationSupportResult> checks) => new()
    {
        FirstChecked = checks.Count,
        FirstSupported = checks.Count(r => r.FirstVerdict == CitationSupportChecker.Supported),
        FirstPartiallySupported = checks.Count(r => r.FirstVerdict == CitationSupportChecker.Partial),
        FirstNotSupported = checks.Count(r => r.FirstVerdict == CitationSupportChecker.NotSupported),
        FirstInsufficientEvidence = checks.Count(r => r.FirstVerdict == CitationSupportChecker.InsufficientEvidence),
        FirstUnverifiable = checks.Count(r => r.FirstVerdict == CitationSupportChecker.Unverifiable),
        SecondChecked = checks.Count(r => r.SecondVerdict != null),
        SecondRaised = checks.Count(r => r.ResolvedBy == "second check"),
        SecondRaisedToPartial = checks.Count(r => r.ResolvedBy == "second check" && r.Verdict == CitationSupportChecker.Partial),
        ToRepair = checks.Count(CitationRepairer.NeedsRepair),
        ToRepairUnjudged = checks.Count(r => r.SecondVerdict == null && CitationRepairer.NeedsRepair(r)),
        FinalChecked = checks.Count,
    };

    public CitationCheckSteps WithRepair(bool ran, int afterSecondPass, int final, IReadOnlyCollection<CitationRepair> repairs, int removed)
    {
        int dropped = repairs.Where(r => r.Pass == 1 && r.Action is "drop_citation" or "delete").Sum(r => r.FlaggedReferences.Count);
        return this with
        {
            RepairRan = ran,
            Rewritten = repairs.Count(r => r.Action == "rewrite"),
            Dropped = dropped,
            Removed = removed,
            LeftOutByRewrite = Math.Max(0, FirstChecked - afterSecondPass - dropped - removed),
            LostInSenseCheck = afterSecondPass - final,
            FinalChecked = final,
        };
    }

    public CitationSupportSummary FirstSummary(CitationSupportSummary afterSecondCheck) => new()
    {
        Checked = FirstChecked,
        Supported = FirstSupported,
        PartiallySupported = FirstPartiallySupported,
        NotSupported = FirstNotSupported,
        InsufficientEvidence = FirstInsufficientEvidence,
        Unverifiable = FirstUnverifiable,
        SecondChecked = afterSecondCheck.SecondChecked,
        SecondCheckAgreed = afterSecondCheck.SecondCheckAgreed,
        UpgradedBySecondCheck = afterSecondCheck.UpgradedBySecondCheck,
    };

    private static string Citations(int n) => $"{n} citation{(n == 1 ? "" : "s")}";
    private static string Was(int n) => n == 1 ? "was" : "were";

    private int SecondUnchanged => SecondChecked - SecondRaised;

    private string SecondCheckSentence()
    {
        int notFully = FirstChecked - FirstSupported;
        string opening = SecondChecked < notFully
            ? $"Of the {notFully} that {Was(notFully)} not fully supported, {SecondChecked} went through a second, independent check with more of the paper's text, which "
            : $"The {SecondChecked} that {Was(SecondChecked)} not fully supported went through a second, independent check with more of the paper's text, which ";
        if (SecondRaisedToPartial is not int partial) return opening + $"raised the verdict for {SecondRaised} of them.";
        int toSupported = SecondRaised - partial;
        string raised = partial == 0
            ? $"raised the verdict to supported for {toSupported} of them"
            : $"raised the verdict to supported for {toSupported} of them and only to partly supported for {partial}";
        return opening + raised + $", and left {SecondUnchanged} unchanged.";
    }

    private string RepairParts()
    {
        if (SecondRaisedToPartial is not int partial || SecondChecked == 0) return "";
        if (SecondUnchanged + partial + ToRepairUnjudged != ToRepair) return "";
        var parts = new List<string> { $"the {SecondUnchanged} the second check left unchanged" };
        if (partial > 0) parts.Add($"the {partial} it raised only to partly supported");
        if (ToRepairUnjudged > 0) parts.Add($"{Citations(ToRepairUnjudged)} it could not judge");
        return ": " + (parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1]);
    }

    public string Paragraph(CitationSupportSummary final)
    {
        if (FirstChecked == 0 && Removed == 0) return "No inline citations were available for the automated support check.";
        var text = new List<string>
        {
            "An automated check compared the part of each cited sentence attributed to a paper with the text of that paper.",
            $"The first check judged {Citations(FirstChecked)}: {FirstSupported} {Was(FirstSupported)} supported, {FirstPartiallySupported} partly supported, {FirstNotSupported} not supported, " +
                (FirstInsufficientEvidence > 0 ? $"{FirstInsufficientEvidence} could not be judged because only the abstract was available and it does not mention the claim, " : "") +
                $"and {FirstUnverifiable} could not be verified.",
        };
        if (SecondChecked > 0) text.Add(SecondCheckSentence());
        if (RepairRan)
        {
            text.Add($"After both checks, {Citations(ToRepair)} {Was(ToRepair)} still not fully supported and went to the repair{RepairParts()}.");
            var done = new List<string>();
            if (Rewritten > 0) done.Add($"rewrote {Rewritten} cited sentence{(Rewritten == 1 ? "" : "s")}");
            if (Dropped > 0) done.Add($"dropped {Citations(Dropped)}, with the sentence when nothing else backed it");
            text.Add(done.Count == 0 ? "The repair changed no sentence." : $"The repair {string.Join(" and ", done)}, and the changed sentences were checked again.");
            if (Removed > 0)
                text.Add($"After that, {Citations(Removed)} that {Was(Removed)} still not supported {Was(Removed)} removed, with the claim when no other citation backed it.");
            int left = FirstChecked - FinalChecked;
            if (LeftOutByRewrite > 0)
                text.Add($"A rewrite that did not keep the reference left out {Citations(LeftOutByRewrite)}; {(LeftOutByRewrite == 1 ? "it is" : "these are")} in no list of citation-audit.json, but the repair log has the sentence before and after.");
            if (left > 0) text.Add($"So {left} of the {Citations(FirstChecked)} first checked left the text, and {FinalChecked} {(FinalChecked == 1 ? "remains" : "remain")}.");
        }
        text.Add(final.FinalSentence());
        text.Add("Every verdict, with the quoted evidence, every repair and every removed citation is listed in citation-audit.json; these are model judgements and should be spot-checked by a human reviewer.");
        return string.Join(" ", text);
    }
}
