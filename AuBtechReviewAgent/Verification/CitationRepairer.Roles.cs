using System;

namespace AuBtechReviewAgent;

// The role of each section of the paper, as the repair prompt names it ("Future research: proposes a study"), and the
// rule that keeps a sentence's role in its section. The audit of two real runs found that the repair, not knowing the
// role, rewrote a direction for future research and the readings in the discussion into restatements of findings; with
// the role it keeps the sentence and drops the citation instead. Fields of the systematic review ("discussionItem") and of
// the multivocal review ("discussion") both map; a part without a fixed role has none. A diagram box ("artifact-n3") is a
// short label: in the Kozak run 4cbfe991 the repair rewrote a hub box into a list of findings, so it was left out with
// all its links, and another into a copy of a box beside it (issue #1503).
public static partial class CitationRepairer
{
    public static string? SectionRole(string field)
    {
        string name = field.EndsWith("Item", StringComparison.Ordinal) ? field[..^"Item".Length] : field;
        if (name.StartsWith("researchAnswer", StringComparison.Ordinal)) return "Answer to a research question: answers it from the findings";
        if (name.StartsWith("artifact-n", StringComparison.Ordinal)) return "Diagram box: names one concept or step in a few words and ends with its [n]; a rewrite narrows the label and never turns it into a sentence, a list or a copy of another box";
        if (name.StartsWith("synthesis", StringComparison.Ordinal) || name.StartsWith("theme", StringComparison.Ordinal)) return "Results: reports what the sources found";
        return name switch
        {
            "discussion" => "Discussion: interprets the findings",
            "futureResearch" => "Future research: proposes a study",
            "implications" => "Implications: says what to do",
            "evidenceLimitations" or "limitations" => "Limitations: says what limits the evidence",
            "rationale" => "Rationale: states the problem and the gap",
            "conclusion" => "Conclusion: says what the findings mean together",
            "summary" => "Summary for practitioners: says what to do or check",
            _ => null,
        };
    }

    public static string RoleRule(string field) =>
        (SectionRole(field) is { } role ? $"SECTION ROLE: {role}.\n" : "") +
        "Keep each sentence's role in its section. If the evidence supports only the finding behind a sentence, not the sentence's reading, proposal or recommendation, prefer \"drop_citation\", so the sentence keeps its role without the citation. Never turn a proposal or a recommendation into a restatement of a finding.";
}
