using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #1008: in run f1029d7e one uncited conclusion sentence that named "practice-based reports" failed the attribution
/// check on every try, and the paper lost its conclusion, limitations, implications and future research. Such a sentence is
/// now dropped in code on the last try, and a part that still fails costs only itself; the paper says so in its place.
/// </summary>
public class ClosingSalvageTests
{
    // The run's sentence, word for word.
    private const string RunSentence = "Evaluations of these mechanisms may be dominated by controlled experiments measuring task-specific metrics, while framework-oriented work proposes multidimensional assessment axes and practice-based reports describe real-world deployment.";
    private const string Conclusion = "Safe agent loops need recovery first, and certification is still open.";

    private static ReviewEvidence Evidence() => new()
    {
        Sources = Enumerable.Range(1, 3).Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2025). Study {r}." }).ToList(),
        BaseFacts = "3 studies.",
    };

    private static readonly List<SynthesisSection> Sections = new()
    {
        new SynthesisSection { Field = "synthesis-1", ThemeId = "T1", Heading = "Recovery", Text = "Supervisors restart failed agent steps [1, 2]." },
    };

    private static string Closing(string conclusion, string implications = "Teams should add supervisors.") => System.Text.Json.JsonSerializer.Serialize(new
    {
        limitations = "Most of the evidence comes from simulation studies.",
        implications,
        futureResearchPoints = new[] { new { point = "Certification needs its own field trials in industrial plants.", population = "industrial plants", outcome = "certification" } },
        conclusion,
    });

    private static Task<ClosingSections?> Write(FakeChatService model, List<string> notes) =>
        ReviewWriter.WriteClosingAsync(model, WritingProfile.Systematic, "agent loops", "Map agent loops", "Included: 3.", Sections,
            "Recovery and oversight work together [1, 2].", Evidence(), 3, notes.Add, Array.Empty<string>(), null, null);

    [Fact]
    public async Task TheRunsUncitedSentenceIsDroppedOnTheLastTryAndEveryPartIsKept()
    {
        var model = new FakeChatService().RespondsWith(_ => Closing($"{Conclusion} {RunSentence}"));
        var notes = new List<string>();

        var closing = await Write(model, notes);

        Assert.Equal(3, model.Prompts.Count);
        Assert.Equal(Conclusion, closing!.Conclusion);
        Assert.Equal("Most of the evidence comes from simulation studies.", closing.EvidenceLimitations);
        Assert.Equal("Teams should add supervisors.", closing.Implications);
        Assert.Contains(notes, n => n.StartsWith("In the conclusion, an uncited sentence that still read as a finding after the last try was dropped in code") && n.EndsWith($"\"{RunSentence}\""));
    }

    [Fact]
    public async Task APartThatStillFailsIsLeftOutAloneAndThePaperSaysSo()
    {
        var model = new FakeChatService().RespondsWith(_ => Closing(Conclusion, implications: "Teams should add supervisors [9]."));
        var notes = new List<string>();

        var closing = await Write(model, notes);

        Assert.Equal(ReviewWriter.ClosingPartUnwrittenText("implications"), closing!.Implications);
        Assert.Equal("The implications could not be written: the language model's answer failed the checks in code on every try.", closing.Implications);
        Assert.Equal(Conclusion, closing.Conclusion);
        Assert.Equal("Most of the evidence comes from simulation studies.", closing.EvidenceLimitations);
        Assert.Equal("Certification needs its own field trials in industrial plants.", closing.FutureResearch);
        Assert.Contains(notes, n => n.StartsWith("The implications failed its checks on the last try and was left out") && n.Contains("9"));
        Assert.DoesNotContain(notes, n => n.StartsWith("The limitations, implications, future research and conclusion could not be written"));
        // Issue #1192: the left-out part is asked for once more, with its reason, and still fails.
        Assert.Equal(4, model.Prompts.Count);
        Assert.Contains(ReviewWriter.ClosingRetryHeading, model.Prompts[^1]);
        Assert.Contains("- the implications: ", model.Prompts[^1]);
        Assert.Contains(notes, n => n.StartsWith("The implications still failed its checks when written again once with the reason"));
    }

    [Fact]
    public async Task APartLeftOutIsWrittenAgainOnceWithTheReasonAndKeptWhenItPasses()
    {
        var model = new FakeChatService().RespondsWith(p => p.Contains(ReviewWriter.ClosingRetryHeading)
            ? Closing("This retry's conclusion is ignored.", implications: "Plant teams should add supervisors before certification.")
            : Closing(Conclusion, implications: "Teams should add supervisors [9]."));
        var notes = new List<string>();

        var closing = await Write(model, notes);

        Assert.Equal(4, model.Prompts.Count);
        Assert.Equal("Plant teams should add supervisors before certification.", closing!.Implications);
        Assert.Equal(Conclusion, closing.Conclusion);
        Assert.Equal("Most of the evidence comes from simulation studies.", closing.EvidenceLimitations);
        Assert.Contains(notes, n => n == "The implications was written again once with the reason it failed, passed its checks and is kept.");
    }

    [Fact]
    public async Task AConclusionThatStillFailsCostsTheClosingAsBefore()
    {
        var model = new FakeChatService().RespondsWith(_ => Closing("Safe agent loops need recovery first [9]."));
        var notes = new List<string>();

        var closing = await Write(model, notes);

        Assert.Null(closing);
        Assert.Contains(notes, n => n.StartsWith("The closing parts were not kept: the conclusion or an answer still failed"));
        Assert.Contains(notes, n => n.StartsWith("The limitations, implications, future research and conclusion could not be written"));
    }

    [Fact]
    public async Task AnAnswerThatPassesIsNotTouched()
    {
        var model = new FakeChatService().RespondsWith(_ => Closing(Conclusion));
        var notes = new List<string>();

        var closing = await Write(model, notes);

        Assert.Single(model.Prompts);
        Assert.Equal(Conclusion, closing!.Conclusion);
        Assert.DoesNotContain(notes, n => n.Contains("dropped in code") || n.Contains("left out"));
    }

    [Fact]
    public void TheSelfCheckReadsTheNoticeAsThePartMissingAndOwnedUpTo()
    {
        string Long(string what) => $"{what} rest on simulation studies of agent loops, and real plants remain unmeasured in every study so far.";
        var parts = PaperSelfCheck.Run(new PaperCheckInput
        {
            Parts = new()
            {
                new("discussionItem", "Discussion", PaperPartKind.Discussion, Long("The findings")),
                new("evidenceLimitationsItem", "Limitations of the evidence", PaperPartKind.Limitations, Long("The limitations")),
                new("implicationsItem", "Implications", PaperPartKind.Implications, ReviewWriter.ClosingPartUnwrittenText("implications")),
                new("futureResearchItem", "Future research", PaperPartKind.FutureResearch, Long("Future trials")),
                new("conclusionItem", "Conclusion", PaperPartKind.Conclusion, Long("Safe loops")),
            },
        }).Checks.Single(c => c.Id == "parts");

        var evidence = Assert.Single(parts.Evidence);
        Assert.Equal(CheckOutcome.Note, parts.Outcome);
        Assert.Equal("The implications is missing, and the paper says a part could not be written.", evidence.Detail);
    }
}
