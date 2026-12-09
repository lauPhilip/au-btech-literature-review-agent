using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #936: in run c65968f9 one uncited sentence of the review's own reading, with the word "quantitative" in it, failed
/// the hard check on every try and the paper lost its whole discussion. The check is now sent back once, and a sentence
/// that still reads as a finding after the last try is dropped in code, with a note.
/// </summary>
public class UncitedSentenceDropTests
{
    private const string RunSentence = "These conceptual framings complement the quantitative findings without independently verifying them.";
    private const string Facts = "2 studies.";

    private static ReviewEvidence Evidence() => new()
    {
        Sources = Enumerable.Range(1, 2).Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2025). Study {r}." }).ToList(),
        BaseFacts = Facts,
    };

    private static readonly List<SynthesisSection> Sections = new()
    {
        new SynthesisSection { Field = "synthesis-1", Heading = "Recovery", Text = "Supervisors restart failed workers [1]. Audits log agent actions [2]." },
    };

    private static string Json(string text) => System.Text.Json.JsonSerializer.Serialize(new { text });

    [Fact]
    public void TheRunsSentenceIsDroppedAndEverythingElseIsKept()
    {
        string text = $"Recovery and auditing answer different parts of one problem. {RunSentence} Oversight needs both.\n\nTeams should plan for supervision early.";
        var notes = new List<string>();

        string kept = ReviewWriter.DropUncitedAttribution(text, Facts, "the discussion", notes);

        Assert.Equal("Recovery and auditing answer different parts of one problem. Oversight needs both.\n\nTeams should plan for supervision early.", kept);
        string note = Assert.Single(notes);
        Assert.StartsWith("In the discussion, an uncited sentence that still read as a finding after the last try was dropped in code, because it names a study design (\"quantitative\")", note);
        Assert.EndsWith($"\"{RunSentence}\"", note);
    }

    [Fact]
    public void ACitedSentenceAndAnAllowedDesignStayAndNothingChangesWithoutAFault()
    {
        const string cited = "Quantitative studies report faster recovery [1]. Oversight needs both.";
        var notes = new List<string>();

        Assert.Equal(cited, ReviewWriter.DropUncitedAttribution(cited, Facts, "the discussion", notes));
        Assert.Equal("Most of the evidence comes from case studies.",
            ReviewWriter.DropUncitedAttribution("Most of the evidence comes from case studies.", Facts, "the limitations", notes, designsAllowed: true));
        Assert.Empty(notes);
    }

    [Fact]
    public void QuantitativeBeforeAMetricIsNotAStudyDesign()
    {
        // Razaq run 3d91b732 (issue #1469) lost the one sentence that tied its themes together to "quantitative".
        const string razaq = "The three themes together address the review objective: Diagnostic Enhancement and Usability covers recognition and interpretability, " +
                             "Data Integration for Diagnosis covers numerical sensor data incorporation, and Model Accuracy and Performance covers quantitative performance metrics.";
        var notes = new List<string>();
        Assert.Equal(razaq, ReviewWriter.DropUncitedAttribution(razaq, Facts, "the discussion", notes));
        Assert.Empty(notes);
        Assert.Null(ReviewWriter.UncitedAttribution("Qualitative differences between the themes remain.", Facts));
        Assert.Contains("names a study design (\"quantitative\")", ReviewWriter.UncitedAttribution("The quantitative and qualitative studies disagree on cost.", Facts));
        Assert.Contains("names a study design (\"qualitative\")", ReviewWriter.UncitedAttribution("The qualitative evidence points to trust.", Facts));
    }

    [Fact]
    public void AWholeParagraphOfFindingsLeavesNoGap()
    {
        var notes = new List<string>();

        string kept = ReviewWriter.DropUncitedAttribution("Oversight needs both.\n\nGains were reported.\n\nTeams should plan early.", Facts, "the discussion", notes);

        Assert.Equal("Oversight needs both.\n\nTeams should plan early.", kept);
        Assert.Contains("attributes it to the sources (\"reported\")", Assert.Single(notes));
    }

    [Fact]
    public async Task TheDiscussionIsSentBackOnceThenKeptWithoutTheSentence()
    {
        string reply = $"Supervisors restart failed workers [1]. Recovery and auditing answer different parts of one problem. {RunSentence}";
        var model = new FakeChatService().RespondsWith(_ => Json(reply));
        var notes = new List<string>();

        string discussion = await ReviewWriter.WriteDiscussionAsync(model, WritingProfile.Systematic, "agent loops", "Map agent loops", Sections, Evidence(), 2, notes.Add);

        Assert.Equal("Supervisors restart failed workers [1]. Recovery and auditing answer different parts of one problem.", discussion);
        Assert.Contains($"YOUR PREVIOUS ANSWER WAS REJECTED: \"{RunSentence}\" has no citation", model.Prompts[1]);
        Assert.Single(model.Prompts, p => p.Contains($"\"{RunSentence}\" has no citation"));
        Assert.Contains(notes, n => n.StartsWith("In the discussion, an uncited sentence that still read as a finding"));
        Assert.DoesNotContain(notes, n => n.StartsWith("Discussion could not be written"));
    }
}
