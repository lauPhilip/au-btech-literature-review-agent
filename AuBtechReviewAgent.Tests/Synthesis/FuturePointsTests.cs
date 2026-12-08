using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #850: the closing writes each future-research point with its EPICOT parts, and code sends back a point without a population or setting and an outcome, once, then keeps it with a note.</summary>
public class FuturePointsTests
{
    private static ReviewWriter.FuturePoint Point(string point, string? population, string? outcome) =>
        new() { Point = point, Population = population, Outcome = outcome };

    private static readonly ReviewWriter.FuturePoint Good = Point("Trials with nurses on hospital wards should measure missed doses.", "nurses on hospital wards", "missed doses");

    [Fact]
    public void APointWithAPopulationAndAnOutcomeInItsOwnWordsPasses()
    {
        Assert.Null(ReviewWriter.FuturePointsProblem(new[] { Good }));
        Assert.Null(ReviewWriter.FuturePointsProblem(new[] { Good, Good, Good, Good }));
    }

    [Theory]
    [InlineData(null, "missed doses", "population or setting")]
    [InlineData("", "missed doses", "population or setting")]
    [InlineData("nurses on hospital wards", " ", "outcome")]
    public void APointWithoutAPopulationOrAnOutcomeIsNamedAndSentBack(string? population, string? outcome, string missing)
    {
        string? problem = ReviewWriter.FuturePointsProblem(new[] { Point(Good.Point!, population, outcome) });

        Assert.Contains(missing, problem);
        Assert.Contains("\"Trials with nurses on hospital wards should measure missed doses.\"", problem);
    }

    [Fact]
    public void ThePopulationAndTheOutcomeMustAlsoBeInThePointsOwnSentence()
    {
        string? problem = ReviewWriter.FuturePointsProblem(new[] { Point("More research is needed.", "nurses on hospital wards", "missed doses") });

        Assert.Contains("does not say its population or setting and its outcome in its own sentence", problem);
    }

    [Fact]
    public void NoPointsAnEmptyPointOrTooManyPointsAreSentBack()
    {
        Assert.Contains("must list one to four points", ReviewWriter.FuturePointsProblem(null));
        Assert.Contains("must list one to four points", ReviewWriter.FuturePointsProblem(new List<ReviewWriter.FuturePoint>()));
        Assert.Contains("has no \"point\" sentence", ReviewWriter.FuturePointsProblem(new[] { Point(" ", "nurses", "doses") }));
        Assert.Contains("lists 5 points", ReviewWriter.FuturePointsProblem(Enumerable.Repeat(Good, 5).ToList()));
    }

    [Theory]
    [InlineData("Within Economic Competitiveness Conditions, whether the gap between modeled operational savings and farmer doubt reflects differences in farm scale across farm settings, and how this affects adoption willingness.", true)]
    [InlineData("How farm scale changes adoption willingness across farm settings.", true)]
    [InlineData("Farmer adoption on a larger farm scale.", true)]
    [InlineData("Within Economic Competitiveness Conditions, research should test whether farm scale changes adoption willingness across farm settings.", false)]
    [InlineData("How farm scale changes adoption willingness across farm settings remains untested.", false)]
    [InlineData("Does farm scale change adoption willingness across farm settings?", false)]
    public void AFuturePointMustBeAWholeSentence(string point, bool fragment)
    {
        Assert.Equal(fragment, ReviewWriter.QuestionFragment(point));
        string? problem = ReviewWriter.FuturePointsProblem(new[] { Point(point, "farm settings", "adoption willingness") });
        Assert.Equal(fragment, problem?.Contains("not a whole sentence") == true);
    }

    [Fact]
    public void AProfileWithoutEpicotIsNeverHeldToIt()
    {
        Assert.Null(ReviewWriter.FuturePointsProblem(null, new WritingProfile()));
        Assert.NotNull(ReviewWriter.FuturePointsProblem(null, WritingProfile.Systematic));
    }

    private static ReviewEvidence Evidence() => new()
    {
        Sources = Enumerable.Range(1, 2).Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2025). Study {r}." }).ToList(),
        BaseFacts = "2 studies.",
    };

    private static readonly List<SynthesisSection> Sections = new() { new SynthesisSection { Field = "synthesis-1", Heading = "Logs", Text = "Logging helps recovery [1, 2]." } };

    private static string Reply(string future) =>
        $$"""{"limitations":"The evidence rests on abstracts only [1].","implications":"Teams should add logs [1].","futureResearchPoints":{{future}},"conclusion":"Logging may help recovery."}""";

    private const string Thin = """[{"point":"Replay needs study.","evidence":"few studies","population":"","outcome":"recovery"}]""";
    private const string Whole = """[{"point":"Replay of logs needs study in small teams, with recovery time as the outcome.","evidence":"few studies","population":"small teams","outcome":"recovery time","timeFrame":"six months"},{"point":"A study of audit trails in regulated firms should count faults.","population":"regulated firms","outcome":"faults"}]""";

    [Fact]
    public async Task AThinPointIsSentBackOnceThenFixedOrKeptWithANote()
    {
        var notes = new List<string>();

        var fixedRun = new FakeChatService().Returns(Reply(Thin)).Returns(Reply(Whole));
        var fixedClosing = await ReviewWriter.WriteClosingAsync(fixedRun, WritingProfile.Systematic, "logs", "goal", "2 studies.", Sections, "Logs help [1, 2].", Evidence(), 2, notes.Add);

        Assert.Contains("EPICOT (Brown et al., BMJ 2006)", fixedRun.Prompts[0]);
        Assert.Contains("\"futureResearchPoints\":[{\"point\":\"...\"", fixedRun.Prompts[0]);
        Assert.Contains("Replay needs study.\" does not name the population or setting", fixedRun.Prompts[1]);
        Assert.Equal("Replay of logs needs study in small teams, with recovery time as the outcome. A study of audit trails in regulated firms should count faults.", fixedClosing!.FutureResearch);
        Assert.Contains(notes, n => n.Contains("sent back for a future-research point without its population or outcome (1 of"));
        Assert.DoesNotContain(notes, n => n.Contains("kept although a point"));
        // The points are kept as data too, each part trimmed and an empty part as null.
        Assert.Collection(fixedClosing.FuturePoints!,
            p => { Assert.Equal("small teams", p.Population); Assert.Equal("recovery time", p.Outcome); Assert.Equal("six months", p.TimeFrame); Assert.Null(p.Comparison); },
            p => { Assert.Equal("regulated firms", p.Population); Assert.Equal("faults", p.Outcome); Assert.Null(p.Evidence); });

        notes.Clear();
        var keptRun = new FakeChatService().Returns(Reply(Thin)).Returns(Reply(Thin));
        var keptClosing = await ReviewWriter.WriteClosingAsync(keptRun, WritingProfile.Systematic, "logs", "goal", "2 studies.", Sections, "Logs help [1, 2].", Evidence(), 2, notes.Add);

        Assert.Equal(2, keptRun.Prompts.Count);
        Assert.Equal("Replay needs study.", keptClosing!.FutureResearch);
        Assert.Contains(notes, n => n.StartsWith("The future research was kept although a point still lacks what EPICOT asks for"));
    }

    [Fact]
    public async Task AReviewWithoutEpicotAsksForOneParagraphAndKeepsItsPrompt()
    {
        var model = new FakeChatService().Returns("""{"limitations":"The evidence rests on abstracts only [1].","implications":"Teams should add logs [1].","futureResearch":"Replay needs study.","conclusion":"Logging may help recovery."}""");
        var closing = await ReviewWriter.WriteClosingAsync(model, new WritingProfile(), "logs", "goal", "2 studies.", Sections, "Logs help [1, 2].", Evidence(), 2);

        Assert.Single(model.Prompts);
        Assert.DoesNotContain("EPICOT", model.Prompts[0]);
        Assert.Contains("\"futureResearch\":\"...\"", model.Prompts[0]);
        Assert.Equal("Replay needs study.", closing!.FutureResearch);
        Assert.Null(closing.FuturePoints);
    }

    [Fact]
    public void OnlyThePointsTheParagraphStillHoldsAreKept()
    {
        var points = new List<ReviewWriter.FuturePoint>
        {
            new() { Point = "Replay of logs needs study in small teams.", Population = "small teams", Outcome = "recovery" },
            new() { Point = "Audit trails in regulated firms need study.", Population = "regulated firms", Outcome = "faults" },
        };

        Assert.Equal(2, ReviewWriter.PointsIn(points, "Replay of logs needs study in *small teams*. Audit trails in regulated firms need study.").Count);
        var kept = Assert.Single(ReviewWriter.PointsIn(points, "Replay of logs needs study in small teams. Audit trails need more work."));
        Assert.Equal("small teams", kept.Population);
        Assert.Empty(ReviewWriter.PointsIn(points, ""));
        Assert.Empty(ReviewWriter.PointsIn(null, "Replay of logs needs study in small teams."));
    }
}
