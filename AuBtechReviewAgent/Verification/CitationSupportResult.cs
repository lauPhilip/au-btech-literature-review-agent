using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The records of the citation support check, as written to citation-audit.json. CitedSentence is a sentence in the
// synthesis or discussion with the reference numbers it cites. CitationSupportResult is the verdict on one (sentence,
// reference) pair: supported, partially_supported, not_supported, insufficient_evidence or unverifiable (no text
// available, or the check failed); the evidence basis ("full text" or "abstract only"), which is what the check could look
// at; the quote, and whether it really occurs in the excerpt the model pointed to (a positive verdict whose quote cannot be
// found is downgraded, because the model may have invented the evidence); the part of the sentence attributed to the
// reference, which is what the check judged; the first check's verdict and the independent second check's, run on partly
// supported and not supported citations; and whose verdict is final ("first check" or "second check"). ThemeNote is set
// when a theme subsection cites a study that was not coded under that theme.
//
// CitationSupportSummary counts the verdicts and writes them as sentences for the report; CitationCheckSteps.Paragraph
// puts the final count last. Citations the second repair pass removed are not among the checked ones, so they are counted
// on their own. CheckCache keeps the check's answers with the model they came from (part of the key); when the check goes
// to a fast model (Llm:FastModel), SenseModel names the model of the repair's sense check, which stays on the main model,
// and is null when one model answers both.
public record CitedSentence(string Field, int SentenceIndex, string Sentence, IReadOnlyList<int> References);

public class CitationSupportResult
{
    public string Field { get; set; } = "";
    public int SentenceIndex { get; set; }
    public string Sentence { get; set; } = "";
    public int Reference { get; set; }

    public string Verdict { get; set; } = "";

    public string EvidenceBasis { get; set; } = "";
    public string? EvidenceLocation { get; set; }
    public string? Quote { get; set; }

    public bool QuoteVerified { get; set; }
    public string Reason { get; set; } = "";

    public string? ThemeNote { get; set; }

    public string AttributedText { get; set; } = "";

    public string FirstVerdict { get; set; } = "";

    public string? SecondVerdict { get; set; }
    public string? SecondQuote { get; set; }
    public string? SecondEvidenceLocation { get; set; }
    public string? SecondReason { get; set; }

    public string ResolvedBy { get; set; } = "first check";
}

public class CitationSupportSummary
{
    public int Checked { get; set; }
    public int Supported { get; set; }
    public int PartiallySupported { get; set; }
    public int NotSupported { get; set; }
    public int Unverifiable { get; set; }
    public int InsufficientEvidence { get; set; }
    public int SecondChecked { get; set; }
    public int SecondCheckAgreed { get; set; }
    public int UpgradedBySecondCheck { get; set; }

    public int Removed { get; set; }

    public static CitationSupportSummary From(IEnumerable<CitationSupportResult> results, int removed = 0)
    {
        var list = results.ToList();
        return new CitationSupportSummary
        {
            Checked = list.Count,
            Supported = list.Count(r => r.Verdict == CitationSupportChecker.Supported),
            PartiallySupported = list.Count(r => r.Verdict == CitationSupportChecker.Partial),
            NotSupported = list.Count(r => r.Verdict == CitationSupportChecker.NotSupported),
            Unverifiable = list.Count(r => r.Verdict == CitationSupportChecker.Unverifiable),
            InsufficientEvidence = list.Count(r => r.Verdict == CitationSupportChecker.InsufficientEvidence),
            SecondChecked = list.Count(r => r.SecondVerdict != null),
            SecondCheckAgreed = list.Count(r => r.SecondVerdict != null && r.SecondVerdict == r.FirstVerdict),
            UpgradedBySecondCheck = list.Count(r => r.ResolvedBy == "second check"),
            Removed = removed,
        };
    }

    public string FinalSentence() =>
        $"Of the {Checked} citation{(Checked == 1 ? "" : "s")} in the final text, {Supported} {(Supported == 1 ? "was" : "were")} judged supported, {PartiallySupported} partly supported, {NotSupported} not supported, " +
        (InsufficientEvidence > 0 ? $"{InsufficientEvidence} could not be judged because only the abstract was available and it does not mention the claim, " : "") +
        $"and {Unverifiable} could not be verified.";

    public string ToSentence()
    {
        if (Checked == 0 && Removed == 0) return "No inline citations were available for the automated support check.";
        string text = $"An automated check compared the part of each cited sentence attributed to a paper with the text of that paper. Of {Checked} citation{(Checked == 1 ? "" : "s")} checked, " +
               $"{Supported} {(Supported == 1 ? "was" : "were")} judged supported, {PartiallySupported} partially supported, {NotSupported} not supported, " +
               (InsufficientEvidence > 0 ? $"{InsufficientEvidence} could not be judged because only the abstract was available and it does not mention the claim, " : "") +
               $"and {Unverifiable} could not be verified.";
        if (SecondChecked > 0)
            text += $" {SecondChecked} citation{(SecondChecked == 1 ? " that was" : "s that were")} not fully supported went through a second, independent check with more of the paper's text; it agreed with the first check on {SecondCheckAgreed} and found verbatim support that raised the verdict for {UpgradedBySecondCheck}.";
        if (Removed > 0)
            text += Removed == 1
                ? " 1 citation that was still not supported after the repair was removed, with its claim when no other citation backed it; it is not in the counts above and is listed under RemovedCitations in citation-audit.json."
                : $" {Removed} citations that were still not supported after the repair were removed, with their claim when no other citation backed it; they are not in the counts above and are listed under RemovedCitations in citation-audit.json.";
        return text + " Every verdict, with the quoted evidence, is listed in citation-audit.json; these are model judgements and should be spot-checked by a human reviewer.";
    }
}

public sealed record CheckCache(ReviewCache Cache, string Model, string? SenseModel = null);
