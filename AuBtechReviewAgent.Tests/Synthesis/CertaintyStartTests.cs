using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #1440 and decision 0030: an answer's certainty starts at high when at least 90% of its studies whose design was
/// read are empirical, so one position paper among 42 studies no longer lowers the start to moderate.
/// </summary>
public class CertaintyStartTests
{
    private static CertaintyAssessment Rate(int[] refs, params CertaintySource[] sources) =>
        EvidenceCertainty.Assess(new CertaintyQuestion(1, "RQ1", "How do agent loops recover?", "A [1].", refs, Array.Empty<CertaintyTheme>()),
            sources, CertaintyRule.Default, CertaintyWords.Systematic);

    [Fact]
    public void OneNonEmpiricalStudyAmongManyKeepsTheStartAtHigh()
    {
        // Tasarsu run 8ae1e09d (issue #1440, decision 0030): one position paper among 42 studies rated the answer moderate.
        var many = Enumerable.Range(1, 42).ToArray();
        var a = Rate(many, many.Select(r => new CertaintySource(r, r != 42, false, false, null)).ToArray());
        Assert.Equal("high", a.Start);
        Assert.Equal("41 of the 42 studies are empirical; [42] is not (position papers, system descriptions or reviews), 10% of them or fewer, so the rating still starts at high.",
            a.StartReason);
        Assert.Equal("(high certainty: 42 studies, one not empirical)", a.Phrase);

        var ten = Enumerable.Range(1, 10).ToArray();
        Assert.Equal("high", Rate(ten, ten.Select(r => new CertaintySource(r, r != 10, false, false, null)).ToArray()).Start);
        Assert.Equal("moderate", Rate(ten, ten.Select(r => new CertaintySource(r, r < 9, false, false, null)).ToArray()).Start);
    }

    [Fact]
    public void TheMethodsStateTheShare() =>
        Assert.Contains("The rating starts at high when at least 90% of them are empirical, at moderate when at least half are", EvidenceCertainty.Method());
}
