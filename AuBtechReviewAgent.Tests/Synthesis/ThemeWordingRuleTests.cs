using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issues #808 and #806 (run eff15419): a pointer to an earlier theme was padded into a run-on clause, and a sentence copied a paper's
/// terms (a branch, a credit) without saying what they are. The theme prompt asks for the pointer as its own short clause
/// that is dropped when it adds nothing, and for a term to be explained or left out.
/// </summary>
public class ThemeWordingRuleTests
{
    [Fact]
    public void TheRedThreadRuleAsksForTheCrossReferenceAsItsOwnShortSentenceThatIsDroppedWhenItAddsNothing()
    {
        var evidence = ThemeShapeTests.Evidence(3);
        var first = new EvidenceTheme { Id = "T1", Name = "Logs", Description = "Logging.", Sources = new[] { 1 }.ToList(),
            Codes = new Dictionary<int, IReadOnlyList<string>> { [1] = new[] { "keeps a log" } } };
        var second = new EvidenceTheme { Id = "T2", Name = "Audit", Description = "Auditing.", Sources = new[] { 1 }.ToList() };
        evidence = new ReviewEvidence { Sources = evidence.Sources, Themes = new[] { first, second }, BaseFacts = evidence.BaseFacts };
        string rule = ReviewWriter.RedThreadRule(WritingProfile.Systematic, evidence, second);

        Assert.Contains("as its own short clause or sentence", rule);
        Assert.Contains("The orchestration layer of the reference architecture is reported under architectural security and governance controls [4].", rule);
        Assert.Contains("drop it when it adds nothing", rule);
        Assert.DoesNotContain("(\"as reported under ...\")", rule);
    }

    [Fact]
    public void TheWordingRuleAsksForATermFromAStudyToBeExplainedOrLeftOut()
    {
        string rule = ReviewWriter.WordingRule(WritingProfile.Systematic);
        Assert.Contains("it says in a few words what the term means", rule);
        Assert.Contains("it leaves the detail out", rule);
    }

    [Fact]
    public void TheRedThreadRuleAsksForAStudyWhoseOnlyCodeDoesNotFitTheThemeToBeLeftOutWithItsReason()
    {
        string rule = ReviewWriter.RedThreadRule(WritingProfile.Systematic, ThemeShapeTests.Evidence(3), ThemeShapeTests.Evidence(3).Themes[0]);
        Assert.Contains("whose only code matches the description by a word and not by what it does", rule);
        Assert.Contains("list it in \"leftOut\" with that reason", rule);
    }
}
