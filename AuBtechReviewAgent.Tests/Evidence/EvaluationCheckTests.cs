using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #1173: a study whose extraction found no findings and no evaluation, where the inclusion criteria ask for a
/// documented evaluation, is held back from the coding and every theme with its reason, so it is never cited for a
/// finding. New file, since EvaluationCheck is a new type; the first row is abuaziz2025context of the El-Attar rerun
/// 983144f1 ("(1) not reported", "planned simulations", sample "not reported").
/// </summary>
public class EvaluationCheckTests
{
    private const string Criteria = "Studies that propose an AI method for security operations with a documented evaluation.";

    private static StudyExtraction Study(string category, bool finding, bool sample, string basis = "full text", string? error = null) => new()
    {
        ReferenceNumber = 4,
        Title = "Context-aware alert triage",
        EvidenceBasis = basis,
        Error = error,
        AppraisalCategory = category,
        Method = new EvidencedValue { Value = "planned simulations", Quote = "We plan simulations of the triage.", QuoteVerified = true },
        Sample = sample ? new EvidencedValue { Value = "1,200 alerts", Quote = "We used 1,200 alerts.", QuoteVerified = true } : new EvidencedValue { Value = "not reported" },
        KeyFindings = finding
            ? new() { new EvidencedValue { Value = "Triage time fell by 40%", Quote = "Triage time fell by 40%.", QuoteVerified = true } }
            : new() { new EvidencedValue { Value = "not reported" } },
    };

    private static ReferencedPaper Paper => new(4, "p4", "Context-aware alert triage", "An abstract.", Array.Empty<DocumentChunk>());

    [Theory]
    [InlineData("not_empirical", false, false, "full text", null, true)]
    [InlineData("quantitative_descriptive", false, false, "abstract only", null, true)]
    [InlineData("not_empirical", false, true, "full text", null, true)]
    [InlineData("quantitative_descriptive", false, true, "full text", null, false)]
    [InlineData("not_empirical", true, false, "full text", null, false)]
    [InlineData("not_appraised", false, false, StudyExtractor.NoText, null, false)]
    [InlineData("", false, false, "full text", "Extraction failed: timeout", false)]
    public void AStudyWithNoResultIsHeldBackWhenTheCriteriaAskForAnEvaluation(string category, bool finding, bool sample, string basis, string? error, bool heldBack)
    {
        var e = Study(category, finding, sample, basis, error);
        var held = EvaluationCheck.HeldBack(new[] { Paper }, new[] { e }, Criteria);
        Assert.Equal(heldBack, held.Count == 1);
        if (heldBack) Assert.Equal(new UncodedStudy(4, EvaluationCheck.Reason), held[0]);
        Assert.Empty(EvaluationCheck.HeldBack(new[] { Paper }, new[] { e }, "Studies on AI for security operations."));
    }

    [Theory]
    [InlineData("Studies with a documented evaluation", true)]
    [InlineData("Empirical studies only", true)]
    [InlineData("Papers that report measurable outcomes", true)]
    [InlineData("Studies on knowledge graphs in manufacturing", false)]
    [InlineData("", false)]
    public void TheCriteriaAskForAnEvaluation(string inclusion, bool asks) => Assert.Equal(asks, EvaluationCheck.CriteriaAskForEvaluation(inclusion));
}
