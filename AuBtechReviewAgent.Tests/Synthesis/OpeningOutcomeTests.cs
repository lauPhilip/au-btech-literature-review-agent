using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// A paragraph's opening may not claim a change that its cited findings did not measure (issue #1276): the El-Attar
/// rerun 983144f1 opened a theme on a reduction of false positives and cited a study that measured the share of alerts
/// that are false positives.
/// </summary>
public class OpeningOutcomeTests
{
    private static ReviewEvidence Evidence(string finding) => new()
    {
        Sources = new[]
        {
            new EvidenceSource
            {
                Reference = 3,
                Findings = new[] { new EvidenceFinding("f1", finding, finding) },
            },
            new EvidenceSource { Reference = 5 },
        },
    };

    private const string Aditya = "About 55% of high-severity alerts would be judged false positives by analysts.";

    [Fact]
    public void AReductionOpeningOnAShareOfAlertsIsSentBack()
    {
        string text = "False positive reduction emerges as a consistent benefit of machine learning triage [3]. Analysts judged most alerts benign [3].";

        string? problem = ReviewWriter.OpeningOutcomeProblem(text, Evidence(Aditya), "the subsection");

        Assert.NotNull(problem);
        Assert.Contains("a fall (\"reduction\")", problem);
        Assert.Contains("[3] \"About 55% of high-severity alerts", problem);
    }

    [Theory]
    [InlineData("Machine learning triage reduced false positives by 40% [3].", "The triage model reduced false positives by 40% compared with static rules.")]
    [InlineData("False positives make up most high-severity alerts [3].", Aditya)]
    [InlineData("False positive reduction is a consistent benefit [5].", Aditya)]
    [InlineData("False positive reduction is a consistent benefit.", Aditya)]
    public void AnOpeningItsFindingsBackOrCannotBeCheckedPasses(string text, string finding) =>
        Assert.Null(ReviewWriter.OpeningOutcomeProblem(text, Evidence(finding), "the subsection"));

    [Fact]
    public void EachParagraphOpeningIsChecked()
    {
        string text = "Alerts are mostly benign [3].\n\nDetection accuracy improves with richer logs [3].";

        Assert.Contains("a rise (\"improves\")", ReviewWriter.OpeningOutcomeProblem(text, Evidence(Aditya), "the subsection"));
    }
}
