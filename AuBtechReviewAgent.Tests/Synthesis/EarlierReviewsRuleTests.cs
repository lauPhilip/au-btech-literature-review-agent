using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #850: the discussion prompt names the earlier reviews the run included and asks for the findings to be set against them; a run with none gets the prompt it always had. Issue #1172: a review that feeds a theme is not set against that theme.</summary>
public class EarlierReviewsRuleTests
{
    private static ReviewEvidence Evidence(params (int Reference, string Kind)[] secondary) => new()
    {
        Sources = Enumerable.Range(1, 3).Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2025). Study {r}." }).ToList(),
        BaseFacts = "3 studies.",
        SecondaryStudies = secondary.ToDictionary(s => s.Reference, s => s.Kind),
    };

    private static readonly List<SynthesisSection> Sections = new() { new SynthesisSection { Field = "synthesis-1", Heading = "Logs", Text = "Logging helps recovery [1, 2]." } };

    [Fact]
    public void TheRuleNamesEachEarlierReviewWithItsKindInReferenceOrder()
    {
        Assert.Equal("", ReviewWriter.EarlierReviewsRule(Evidence()));
        string rule = ReviewWriter.EarlierReviewsRule(Evidence((7, "systematic review"), (2, "meta-analysis")));

        Assert.Contains("earlier reviews: [2] (meta-analysis), [7] (systematic review).", rule);
        Assert.Contains("agree or disagree", rule);
        Assert.Contains("never cite one as primary evidence", rule);
        Assert.DoesNotContain("cannot confirm", rule);
    }

    [Fact]
    public void AnEarlierReviewIsNotSetAgainstAThemeItFeeds()
    {
        var evidence = new ReviewEvidence
        {
            Sources = Evidence().Sources,
            SecondaryStudies = new Dictionary<int, string> { [2] = "literature review" },
            Themes = new[]
            {
                new EvidenceTheme { Name = "Detection", Sources = new[] { 1, 2 } },
                new EvidenceTheme { Name = "Response", Sources = new[] { 3 } },
            },
        };
        string rule = ReviewWriter.EarlierReviewsRule(evidence);
        Assert.Contains("[2] is a source of \"Detection\", so it cannot confirm that theme; set it only against themes it does not feed.", rule);
        Assert.DoesNotContain("\"Response\"", rule);
    }

    [Fact]
    public async Task TheDiscussionPromptCarriesTheRuleAndTheCitationLoadRuleOnlyWhenTheRunFoundEarlierReviews()
    {
        var with = new FakeChatService().Returns("""{"text":"An earlier systematic review [3] reached the same view as the studies [1, 2]."}""");
        await ReviewWriter.WriteDiscussionAsync(with, WritingProfile.Systematic, "logs", "goal", Sections, Evidence((3, "systematic review")), 3);
        var without = new FakeChatService().Returns("""{"text":"Logging helps recovery [1, 2]."}""");
        await ReviewWriter.WriteDiscussionAsync(without, WritingProfile.Systematic, "logs", "goal", Sections, Evidence(), 3);

        Assert.Contains("earlier reviews: [3] (systematic review).", with.Prompts[0]);
        Assert.Contains(ReviewWriter.CitationLoadRule(WritingProfile.Systematic), with.Prompts[0]);
        Assert.DoesNotContain("earlier reviews", without.Prompts[0]);
        Assert.Contains(ReviewWriter.CitationLoadRule(WritingProfile.Systematic), without.Prompts[0]);
    }
}
