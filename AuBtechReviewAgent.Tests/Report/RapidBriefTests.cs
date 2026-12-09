using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The parts of a rapid review's brief written in code (decision 0021, issue #1442): the five-sentence summary, the
/// scope, the shortcut table of the method box and the evidence table. The whole brief of a fake run is pinned by
/// ReviewPaperTests (Golden/rapid-main.tex); these cases cover what that run does not reach.
/// </summary>
public class RapidBriefTests
{
    private static ReviewState Rapid(TargetedScreeningRecord? screening = null, int included = 4) => new()
    {
        Method = RapidProfile.Key, SearchQuery = " agent loops ", ReviewObjective = "Map agent loop safety.", YearFrom = 2020, YearTo = 2026,
        YearReason = "Agent loops took off after 2020.", MaxResultsPerSource = 50, ResearchQuestions = new() { "How do loops recover", "" },
        SelectedSources = new() { "arxiv", "openalex", "crossref" }, UnavailableSources = new() { "crossref" },
        Stats = new ReviewStats { TotalIdentified = 100, Screened = 80, Included = included, OtherLanguage = 2 },
        TargetedScreening = screening,
    };

    public static TheoryData<TargetedScreeningRecord?, string> Screenings => new()
    {
        { new TargetedScreeningRecord { Screened = 80, ScreenedTwice = 30, AuditKappa = 0.912 }, "30 of 80 records were screened twice, and the audit sample's agreement (kappa 0.91) let the rest be screened once" },
        { new TargetedScreeningRecord { Screened = 80, ScreenedTwice = 80, AuditKappa = 0.5, EveryRecordTwice = true }, "every record was screened twice, because the audit sample's agreement (kappa 0.50) was below 0.8" },
        { new TargetedScreeningRecord { Screened = 80, ScreenedTwice = 80 }, "every record was screened twice;" },
        { null, "each record was screened as the protocol set out" },
    };

    [Theory]
    [MemberData(nameof(Screenings))]
    public void TheSummaryHasFiveSentencesAndOneIsTheModels(TargetedScreeningRecord? screening, string screened)
    {
        var state = Rapid(screening);
        state.ThematicSynthesis = new ThematicCodebook { Themes = { new Theme { Name = "Recovery" }, new Theme { Name = "Audit" } } };
        string @abstract = "Background: Loops act alone.\n\nMethods: m.\n\nResults: " + AbstractFrame.CountsText(state.Stats, 2, 0)
            + " Loops recover through supervisor checks. Audits help.\n\nInterpretation: Oversight matters.";

        var sentences = RapidSummaryText.Sentences(state, @abstract, themed: true);

        Assert.Equal(5, sentences.Count);
        Assert.Equal("This rapid review gives a fast overview of research on “agent loops”.", sentences[0]);
        Assert.Equal("It searched arXiv and OpenAlex for records in English published from 2020 to 2026, screened 80 records and included 4 studies.", sentences[1]);
        Assert.Equal("The studies form two themes: “Recovery” and “Audit”.", sentences[2]);
        Assert.Equal("Loops recover through supervisor checks.", sentences[3]);
        Assert.Contains(screened, sentences[4]);
        Assert.Equal("Oversight matters.", RapidSummaryText.Sentences(state, "Background: b.\n\nMethods: m.\n\nInterpretation: Oversight matters.", true)[3]);
        Assert.Equal(RapidSummaryText.NoModelSentence, RapidSummaryText.Sentences(state, "One plain paragraph.", true)[3]);
    }

    [Fact]
    public void TheSummaryAndScopeSayWhatARunWithNoStudiesOrThemesFound()
    {
        Assert.Equal("No study met the criteria, so this overview has no findings.", RapidSummaryText.Sentences(Rapid(included: 0), "", false)[2]);
        Assert.Equal("The included studies could not be grouped into themes.", RapidSummaryText.Sentences(Rapid(), "", false)[2]);

        Assert.Equal("This brief is a fast starting point on “agent loops”, not a full systematic review. The reviewer's aim: “Map agent loop safety”. "
            + "RQ1: How do loops recover. It covers studies in English published from 2020 to 2026, because “Agent loops took off after 2020”. "
            + "The box below lists every shortcut it took and the bias each may bring, and the full method is in the appendix.", RapidSummaryText.Scope(Rapid()));
        var forManagers = Rapid();
        forManagers.Audience = "Hospital IT managers.";
        Assert.Contains("because “Agent loops took off after 2020”. The reviewer made it for “Hospital IT managers”. The box below", RapidSummaryText.Scope(forManagers));
    }

    [Fact]
    public void TheShortcutTableNamesEachShortcutWhatTheRunDidAndItsBias()
    {
        var rows = RapidShortcutText.Rows(Rapid(new TargetedScreeningRecord { Screened = 80, ScreenedTwice = 80, Audit = 16, AuditKappa = 0.5, EveryRecordTwice = true }));

        Assert.Equal(6, rows.Count);
        Assert.Equal(new RapidShortcut("Time limit", "2020 to 2026: “Agent loops took off after 2020”", "Older and newer studies are missed"), rows[1]);
        Assert.Equal("2 records removed for their language; no records with no language named kept", rows[2].ThisRun);
        Assert.Equal("2 databases, at most 50 records from each", rows[3].ThisRun);
        Assert.Equal("80 records of 80 screened twice; audit sample of 16, kappa 0.50; below 0.8, so every record was screened twice", rows[5].ThisRun);
        Assert.Equal("Not recorded for this run", RapidShortcutText.Rows(Rapid())[5].ThisRun);
        Assert.Contains(@"\captionof{table}{" + RapidShortcutText.TableCaption + "}", RapidShortcutText.Latex(Rapid(), PaperLatex.Escape));
    }

    [Fact]
    public void TheEvidenceTableGivesOneRowPerStudyAndMarksAValueWithoutItsQuote()
    {
        var found = new StudyExtraction
        {
            ReferenceNumber = 2, StudyType = "case study", Sample = new EvidencedValue { Value = "12 teams & 3 firms", QuoteVerified = true },
            KeyFindings = { new EvidencedValue { Value = "not reported" }, new EvidencedValue { Value = "Loops recover", QuoteVerified = true } },
            Appraisal = { new AppraisalAnswer { Answer = "yes" }, new AppraisalAnswer { Answer = "no" } },
        };
        var failed = new StudyExtraction { ReferenceNumber = 1, Error = "timeout" };

        string tex = RapidEvidenceTable.Latex(new[] { found, failed }, PaperLatex.Escape);

        Assert.True(tex.IndexOf(@"{\cite{ref1}} & \multicolumn{4}{l}{Extraction failed.}", StringComparison.Ordinal) < tex.IndexOf(@"{\cite{ref2}}", StringComparison.Ordinal));
        Assert.Contains(@"{\cite{ref2}} & case study & 12 teams \& 3 firms & Loops recover & 1 of 2 \\", tex);
        Assert.DoesNotContain(RapidEvidenceTable.DaggerNote, tex);

        found.KeyFindings[1].QuoteVerified = false;
        Assert.Contains(@"Loops recover$^{\dagger}$", RapidEvidenceTable.Latex(new[] { found }, PaperLatex.Escape));
        Assert.Contains(RapidEvidenceTable.DaggerNote, RapidEvidenceTable.Latex(new[] { found }, PaperLatex.Escape));
        Assert.Equal("", RapidEvidenceTable.Latex(Array.Empty<StudyExtraction>(), PaperLatex.Escape));

        var rows = RapidEvidenceTable.Rows(new[] { found, failed });
        Assert.Equal(new[] { 1, 2 }, rows.Select(r => r.Reference));
        Assert.True(rows[0].Failed);
        Assert.Equal(("case study", "Loops recover", "1 of 2"), (rows[1].Type, rows[1].Finding?.Value, rows[1].Met));
    }

    [Fact]
    public void TheEvidenceMapNoteNamesTheStudiesPlacedInNoThemeAndIsEmptyWithoutNotes()
    {
        Assert.Equal("", PrismaReviewEngine.EvidenceMapNote(new ThematicCodebook()));
        var book = new ThematicCodebook { Uncoded = { new UncodedStudy(3, "Off topic."), new UncodedStudy(5, "No findings") } };
        Assert.Equal("Not placed in a theme: [3] Off topic; [5] No findings.", PrismaReviewEngine.EvidenceMapNote(book));
    }
}
