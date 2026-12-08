using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #1154: Table A.1's inclusion rationale printed a first screening that argued for exclusion and code messages
/// from the screening log. The column gives the reason in plain words and one short phrase for a disagreement.
/// </summary>
public class InclusionRationaleTextTests
{
    [Theory]
    [InlineData("The paper applies a knowledge graph to fault diagnosis.", "The paper applies a knowledge graph to fault diagnosis.")]
    [InlineData("(Reason set to off-topic in code: the screener found that what the record is about (\"robots\") is not the subject of the review.) The paper applies AI to diagnosis.",
        "The paper applies AI to diagnosis.")]
    [InlineData("(Kept in code: the record has no abstract, so its title alone cannot show this part of the inclusion criterion with a quote: method. It goes on to its full text, flagged for a person.) The title names fault diagnosis.",
        "The title names fault diagnosis. (It has no abstract, so it was kept for a person to check.)")]
    [InlineData("The two independent screenings disagreed (first: Excluded, second: Included); a third reading against the criteria decided Included, and the record is flagged for human attention. Third reading: The study evaluates an LLM for incident diagnosis.",
        "The study evaluates an LLM for incident diagnosis. (The two screenings disagreed, and a third reading included it.)")]
    [InlineData("The two independent screenings disagreed (first: Excluded, second: Included), so the record was kept and flagged for human attention. First screening: The paper studies incident diagnosis in distributed systems, not knowledge graphs.",
        InclusionRationaleText.KeptOnDisagreement)]
    [InlineData("The two independent screenings disagreed (first: Included, second: Excluded) and the third reading could not be made, so the record was kept and flagged for human attention. First screening: (Excluded in code: the record does not show this part. The screener had decided Included.) It proposes an AI method.",
        "It proposes an AI method. (The two screenings disagreed, so it was kept and flagged for a person to check.)")]
    [InlineData("", "")]
    public void The_rationale_gives_the_reason_for_inclusion_without_code_messages(string reasoning, string expected) =>
        Assert.Equal(expected, InclusionRationaleText.For(reasoning));
}
