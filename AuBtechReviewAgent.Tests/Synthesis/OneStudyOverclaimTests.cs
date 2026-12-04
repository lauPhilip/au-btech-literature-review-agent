using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #967: run b0ead76c rested its synthesis on one coded study and still wrote "adaptive planning is essential for
/// fault tolerance" (no citation), "This demonstrates that ...", two themes of that one study, the second repeating the
/// first nearly word for word, and a whole sentence as a concept-map box. Each check is pinned down here; the run as a
/// whole is in OneStudySynthesisRunTests.
/// </summary>
public class OneStudyOverclaimTests
{
    internal const string Essential = "The comparative evaluation indicates that adaptive planning is essential for fault tolerance.";
    internal const string Demonstrates = "This demonstrates that damage-aware test policies outperform fixed schedules [1].";
    internal const string Box9 = "A simulation study [1] demonstrates that sequential Bayesian planning synthesizes damage-aware test policies that significantly outperform non-adaptive strategies";

    internal static ReviewEvidence Evidence(int studies, string finding = "Adaptive policies found more faults than fixed ones.") => new()
    {
        Sources = Enumerable.Range(1, Math.Max(studies, 1)).Select(r => new EvidenceSource
        {
            Reference = r, ReferenceLine = $"Author {r} (2025). Study {r}.",
            Findings = new[] { new EvidenceFinding($"F{r}.1", finding, finding) },
        }).ToList(),
        Themes = studies == 0 ? Array.Empty<EvidenceTheme>()
            : new[] { new EvidenceTheme { Id = "T1", Name = "Adaptive planning", Sources = Enumerable.Range(1, studies).ToList() } },
        BaseFacts = $"{studies} studies.",
    };

    [Fact]
    public void EvidenceIsThinOnlyWhenTheThemesRestOnOneStudy()
    {
        Assert.True(ReviewWriter.IsThinEvidence(Evidence(1)));
        Assert.False(ReviewWriter.IsThinEvidence(Evidence(2)));
        Assert.False(ReviewWriter.IsThinEvidence(Evidence(0)));
        Assert.Equal("", ReviewWriter.ThinEvidenceRule(Evidence(3), WritingProfile.Systematic));
        Assert.Contains("The themes rest on one study only", ReviewWriter.ThinEvidenceRule(Evidence(1), WritingProfile.Systematic));
    }

    [Fact]
    public void TheRunsTwoSentencesAreSentBackOnOneStudyAndNotOnSeveral()
    {
        Assert.Contains("says \"essential\"", ReviewWriter.ThinOverclaimProblem(Essential, Evidence(1), "the discussion"));
        Assert.Contains("hedge it", ReviewWriter.ThinOverclaimProblem(Essential, Evidence(1), "the discussion"));
        Assert.Contains("says \"demonstrates\"", ReviewWriter.ThinOverclaimProblem(Demonstrates, Evidence(1), "the discussion"));
        Assert.Null(ReviewWriter.ThinOverclaimProblem(Essential + " " + Demonstrates, Evidence(4), "the discussion"));
    }

    [Theory]
    [InlineData("Adaptive planning may suggest a route to fault tolerance.")]
    [InlineData("The study does not prove that adaptive planning scales [1].")]
    [InlineData("A significant gap remains in field evaluation.")]
    [InlineData("Figure 2 shows that the policies converge.")]
    [InlineData("The authors call the step \"essential\" for safety [1].")]
    [InlineData("A demonstrator was built for one test rig [1].")]
    [InlineData("A single study, on semiconductor test planning, found that adaptive policies detected more faults [1].")] // OneSourceRule's answer form (#962)
    [InlineData("On the evidence of a single study, on semiconductor test planning, adaptive planning may improve fault detection.")] // and its conclusion form
    public void OrdinaryWordingPassesOnOneStudy(string sentence) =>
        Assert.Null(ReviewWriter.ThinOverclaimProblem(sentence, Evidence(1), "the discussion"));

    [Fact]
    public void SignificantlyNeedsAReportedTest()
    {
        const string sentence = "Adaptive policies significantly reduced test time [1].";
        Assert.Contains("\"significantly\"", ReviewWriter.ThinOverclaimProblem(sentence, Evidence(1), "the discussion"));
        Assert.Null(ReviewWriter.ThinOverclaimProblem(sentence, Evidence(1, "Test time fell by 30 % (p < 0.01)."), "the discussion"));
    }

    [Fact]
    public void AnUncitedOverclaimIsDroppedAndACitedOneIsKeptWithANote()
    {
        var notes = new List<string>();
        string text = $"Adaptive policies found more faults [1]. {Essential} {Demonstrates}";

        string kept = ReviewWriter.DropThinOverclaims(text, Evidence(1), "the discussion", notes);

        Assert.Equal($"Adaptive policies found more faults [1]. {Demonstrates}", kept);
        Assert.Contains(notes, n => n.StartsWith("In the discussion, an uncited sentence that still claimed more than one study carries (\"essential\") was dropped in code"));
        Assert.Contains(notes, n => n.StartsWith("In the discussion, a cited sentence was kept although it says \"demonstrates\""));
        Assert.Equal(text, ReviewWriter.DropThinOverclaims(text, Evidence(3), "the discussion", new List<string>()));
    }

    [Fact]
    public void OneCodedStudyAsksForExactlyOneTheme()
    {
        Assert.Equal((1, 1), ThematicSynthesis.ThemeRange(1, 8));
        Assert.Equal((2, 2), ThematicSynthesis.ThemeRange(2, 8));
    }

    [Fact]
    public void TwoThemesOnTheSameOneStudyAreSentBackToBeMerged()
    {
        var codes = new List<ThematicCode>
        {
            new() { Id = "C1", Reference = 1, Label = "adaptive planning" },
            new() { Id = "C2", Reference = 1, Label = "damage-aware policies" },
            new() { Id = "C3", Reference = 2, Label = "fault recovery" },
            new() { Id = "C4", Reference = 3, Label = "fault recovery" },
        };
        string? problem = ThematicSynthesis.SameStudyThemesProblem(new (string Name, IEnumerable<string> Codes)[] { ("Planning", new[] { "C1" }), ("Policies", new[] { "C2" }), ("Recovery", new[] { "C3", "C4" }) }, codes);
        Assert.Equal("the themes \"Planning\" and \"Policies\" all rest on the same one study ([1]). Merge them into one theme: two themes of one study add length and no synthesis.", problem);
        Assert.Null(ThematicSynthesis.SameStudyThemesProblem(new (string Name, IEnumerable<string> Codes)[] { ("Planning", new[] { "C1", "C2" }), ("Recovery", new[] { "C3", "C4" }) }, codes));
        Assert.Null(ThematicSynthesis.SameStudyThemesProblem(new (string Name, IEnumerable<string> Codes)[] { ("Planning", new[] { "C1" }), ("Recovery", new[] { "C1", "C3" }) }, codes));
    }

    [Fact]
    public void ANearVerbatimRepeatOfAnotherThemeIsLeftOutAndAPointerStays()
    {
        const string first = "Sequential Bayesian planning synthesizes damage-aware test policies for autonomous systems [1].";
        var sections = new List<SynthesisSection>
        {
            new() { Field = "synthesis-1", Heading = "Adaptive planning", Text = $"{first} It found more faults than fixed schedules [1]." },
            new() { Field = "synthesis-2", Heading = "Test policies", Text = "Policies adapt to observed damage [1]. Sequential Bayesian planning synthesizes damage-aware test policies for the autonomous systems [1]. Fixed schedules missed late faults [1]." },
        };
        var coverage = new List<ThemeCoverage> { new() { Field = "synthesis-1" }, new() { Field = "synthesis-2" } };

        ReviewWriter.DropNearVerbatimRepeats(sections, coverage);

        Assert.Equal("Policies adapt to observed damage [1]. Fixed schedules missed late faults [1].", sections[1].Text);
        Assert.StartsWith("A sentence that repeated one under \"Adaptive planning\" nearly word for word was left out in code", Assert.Single(coverage[1].WritingNotes!));
        Assert.Null(coverage[0].WritingNotes);
    }

    [Fact]
    public void ARepeatThatCitesASourceOfItsOwnOrAddsWordsIsKept()
    {
        Assert.False(ReviewWriter.IsNearVerbatim("Bayesian planning finds faults earlier than fixed schedules in field trials of rovers [2].", "Bayesian planning finds faults [1]."));
        var sections = new List<SynthesisSection>
        {
            new() { Field = "synthesis-1", Heading = "A", Text = "Supervisors restart failed workers within seconds of a crash [1]." },
            new() { Field = "synthesis-2", Heading = "B", Text = "Supervisors restart failed workers within seconds of a crash [1, 2]. Audits log actions [2]." },
        };
        var coverage = new List<ThemeCoverage> { new() { Field = "synthesis-2" } };

        ReviewWriter.DropNearVerbatimRepeats(sections, coverage);

        Assert.StartsWith("Supervisors restart failed workers", sections[1].Text);
        Assert.Contains("was kept, because it cites a source the earlier one does not", Assert.Single(coverage[0].WritingNotes!));
    }

    [Theory]
    [InlineData(Box9, "has 17 words")]
    [InlineData("Adaptive planning [1] for rovers", "has a citation inside it")]
    [InlineData("Significantly faster fault detection [1]", "says \"Significantly\"")]
    [InlineData("Adaptive planning", "cites no study")]
    public void AConceptMapBoxThatIsNotAShortConceptIsNamed(string label, string expected) =>
        Assert.Contains(expected, ArtifactBuilder.ConceptBoxProblem(label));

    [Theory]
    [InlineData("Damage-aware test policies [1]")]
    [InlineData("Adaptive planning [2]")]
    [InlineData("Fault tolerance [1, 2]")]
    public void AShortConceptPasses(string label) => Assert.Null(ArtifactBuilder.ConceptBoxProblem(label));
}
