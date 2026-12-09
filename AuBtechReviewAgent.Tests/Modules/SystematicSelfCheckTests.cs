using System.Text.Json;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The self-check of a finished systematic review: the fake run of the module kit (scripted fake model) checks its
/// own paper, writes self-check.json, puts it in the archive and counts the outcomes in the ledger.
/// </summary>
public class SystematicSelfCheckTests
{
    [Fact]
    public async Task AFinishedRunChecksItsPaperAndKeepsTheResultInTheArchiveAndLedger()
    {
        var run = await ModuleKit.RunAsync("systematic");

        var file = JsonSerializer.Deserialize<PaperSelfCheckFile>(run.Archive[PaperSelfCheckFile.FileName])!;
        Assert.Equal(13, file.Checks.Count);
        Assert.Equal(13, file.Passed + file.Notes + file.Faults);
        Assert.All(file.Checks, c => Assert.Contains(c.Outcome, new[] { CheckOutcome.Pass, CheckOutcome.Note, CheckOutcome.Fault }));

        var ledger = GallerySnapshot.LoadLedger(run.Folder)!;
        Assert.Equal(file.Passed, ledger.Stats.SelfCheckPassed);
        Assert.Equal(file.Notes, ledger.Stats.SelfCheckNotes);
        Assert.Equal(file.Faults, ledger.Stats.SelfCheckFaults);
        Assert.Equal(file.Faults, SystematicSelfCheck.Load(run.Folder)!.Faults);
        // Issue #845: the records per source of the fake run add up to its flow diagram, and the check says so.
        Assert.Equal(CheckOutcome.Pass, file.Checks.Single(c => c.Id == "numbers").Outcome);
    }

    [Fact]
    public void TheFactsNameEachCountOfTheLedger()
    {
        var state = new ReviewState
        {
            Stats = new ReviewStats { TotalIdentified = 40, DuplicatesRemoved = 6, Screened = 34, Included = 4, Excluded = 30, FullTextRetrieved = 3 },
            SynthesizedRecords = new() { new() { VenueType = "Journals" }, new() { VenueType = "Journals" }, new() { VenueType = "Preprints" }, new() { VenueType = "Other" } },
        };

        var facts = SystematicSelfCheck.Facts(state).ToDictionary(f => f.Label, f => f.Value);

        Assert.Equal(40, facts["records identified"]);
        Assert.Equal(1, facts["studies read from the abstract"]);
        Assert.Equal(2, facts["journal papers"]);
        Assert.Equal(1, facts["preprint papers"]);
        Assert.False(facts.ContainsKey("themes"));
    }

    [Fact]
    public void ARunWithoutAReportHasNoSelfCheck()
    {
        string folder = Path.Join(Path.GetTempPath(), "selfcheck-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            Assert.Null(SystematicSelfCheck.WriteFile(folder, new ReviewState()));
            Assert.False(File.Exists(Path.Join(folder, PaperSelfCheckFile.FileName)));
        }
        finally { TestFolders.TryDelete(folder); }
    }

    [Fact]
    public void AStudyPlacedInNoThemeIsNotCitedWithTheCodebooksReason()
    {
        var state = new ReviewState
        {
            Stats = new ReviewStats { Included = 2 },
            SynthesizedRecords = new() { new() { ReferenceNumber = 1 }, new() { ReferenceNumber = 2 } },
            ThematicSynthesis = new ThematicCodebook
            {
                Themes = new() { new Theme { Id = "T1", Name = "Defects", Studies = new() { 1 }, SingleStudyReason = "the only study of defects" } },
                Uncoded = new() { new UncodedStudy(2, "about design, not safety") },
            },
        };
        var report = new PrismaReport
        {
            AbstractItem = "Two studies were included.",
            SynthesisSections = new() { new SynthesisSection { Field = "synthesis-1", ThemeId = "T1", Heading = "Defects", Text = "Agents cut defects [1]." } },
        };

        var check = PaperSelfCheck.Run(SystematicSelfCheck.Input(report, state, new SystematicSelfCheck.Audit(null, null, 0, Array.Empty<UncodedStudy>())))
            .Checks.Single(c => c.Id == "coverage");

        Assert.Equal(CheckOutcome.Note, check.Outcome);
        Assert.Equal("Not cited: placed in no theme: about design, not safety", check.Evidence[0].Detail);
        Assert.Equal("Rests on one study: the only study of defects", check.Evidence[1].Detail);

        // Issue #1030: in a structured abstract the parts written in code are code text, so the number check reads only the model's parts.
        report.AbstractItem = "Background: Agents slip.\n\nMethods: The search covered arXiv on 2026-12-06 (UTC).\n\nResults: "
            + AbstractFrame.CountsText(state.Stats, 1, 1) + " Agents cut defects.\n\nRegistration: The review was not registered.";
        var input = SystematicSelfCheck.Input(report, state, new SystematicSelfCheck.Audit(null, null, 0, Array.Empty<UncodedStudy>()));
        Assert.Equal("Agents slip.\n\nAgents cut defects.", input.Parts.Single(p => p.Kind == PaperPartKind.Abstract).Text);
        Assert.Contains("2026-12-06", input.Parts.Single(p => p.Kind == PaperPartKind.CodeWritten && p.Field == "abstractItem").Text);
        Assert.Equal(CheckOutcome.Pass, PaperSelfCheck.Run(input).Checks.Single(c => c.Id == "numbers").Outcome);
        Assert.False(input.AnswersInConclusion);

        // Issue #1201: when the conclusion stands in for the answers, the answers check reads it.
        report.ConclusionAnswersQuestions = true;
        Assert.True(SystematicSelfCheck.Input(report, state, new SystematicSelfCheck.Audit(null, null, 0, Array.Empty<UncodedStudy>())).AnswersInConclusion);
    }

    [Fact]
    public void ARapidRunIsCheckedAsABriefWithTheSixPrismaRrItems()
    {
        var state = new ReviewState
        {
            Method = RapidProfile.Key, ResearchQuestions = new() { "How do loops recover?" }, YearFrom = 2020, YearTo = 2026,
            Stats = new ReviewStats { Included = 1 }, SynthesizedRecords = new() { new() { ReferenceNumber = 1 } },
            TargetedScreening = new TargetedScreeningRecord { Screened = 10, ScreenedTwice = 4, AuditKappa = 0.9 },
        };
        var report = new PrismaReport { AbstractItem = "One study was included.", SynthesisResultsItem = "One study shows that agent loops recover from their errors through supervisor checks, careful logging and regular audits [1]." };
        var audit = new SystematicSelfCheck.Audit(null, null, 0, Array.Empty<UncodedStudy>());

        var file = PaperSelfCheck.Run(SystematicSelfCheck.Input(report, state, audit));

        Assert.Equal(19, file.Checks.Count);
        Assert.Equal(Enumerable.Range(1, 19), file.Checks.Select(c => c.Number));
        Assert.Equal(new[] { CheckOutcome.Pass, CheckOutcome.Pass, CheckOutcome.Note, CheckOutcome.Note, CheckOutcome.Note, CheckOutcome.Pass },
            file.Checks.Skip(13).Select(c => c.Outcome));
        Assert.Equal("PRISMA-RR 1: Decisions planned in advance", file.Checks[13].Title);
        Assert.Contains("the audit's kappa was 0.90", file.Checks[13].Summary);
        Assert.Equal((CheckOutcome.Pass, "Findings present"), (file.Checks.Single(c => c.Id == "parts").Outcome, file.Checks.Single(c => c.Id == "parts").Title));
        Assert.Equal(CheckOutcome.Pass, file.Checks.Single(c => c.Id == "answers").Outcome);

        state.Audience = "Hospital IT managers";
        var told = PaperSelfCheck.Run(SystematicSelfCheck.Input(report, state, audit)).Checks[15];
        Assert.Equal((CheckOutcome.Note, "PRISMA-RR 3: Involvement of knowledge users"), (told.Outcome, told.Title));
        Assert.StartsWith("In part: the scope names who the overview is for", told.Summary);

        state.TargetedScreening = null;
        var missing = PaperSelfCheck.Run(SystematicSelfCheck.Input(report, state, audit)).Checks[13];
        Assert.Equal(CheckOutcome.Fault, missing.Outcome);
        Assert.Equal("The rule is in the protocol, but the ledger holds no record of the targeted second screening.", missing.Evidence[0].Detail);

        state.Method = "systematic";
        Assert.Equal(13, PaperSelfCheck.Run(SystematicSelfCheck.Input(report, state, audit)).Checks.Count);

        state.Method = LivingProfile.Key;
        state.Living = new LivingPlan();
        var living = PaperSelfCheck.Run(SystematicSelfCheck.Input(report, state, audit)).Checks.Skip(13).ToList();
        Assert.Equal(new[] { "prisma-lsr-l1", "prisma-lsr-l2", "prisma-lsr-l3", "prisma-lsr-l4" }, living.Select(c => c.Id));
        Assert.Equal(new[] { CheckOutcome.Pass, CheckOutcome.Pass, CheckOutcome.Pass, CheckOutcome.Note }, living.Select(c => c.Outcome));
        Assert.Equal("Not applicable: this is the first version.", living[1].Summary);
        state.Living = null;
        Assert.Equal(CheckOutcome.Fault, PaperSelfCheck.Run(SystematicSelfCheck.Input(report, state, audit)).Checks[13].Outcome);
    }
}
