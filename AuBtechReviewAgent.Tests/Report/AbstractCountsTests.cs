using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The abstract's record counts (issue #118): the front-matter facts list every record removed before screening, and
/// an abstract that gives both the records identified and the records screened must give every removal between them.
/// Since issue #1030 the systematic abstract's counts, methods, objectives, funding and registration are written in code
/// (AbstractFrame), so they are pinned here too: no, one and many studies, and a search whose day was not recorded.
/// The facts' excluded count holds the peer-reviewed-only filter's exclusions, so screened adds up there too (#1105).
/// Findings that give the records identified or screened again, right after the counts, are named (#1115).
/// </summary>
public class AbstractCountsTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "abstract-counts-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private static ReviewStats Stats(int identified, int duplicates, int outsideYears, int capped, int errors, int screened) => new()
    {
        TotalIdentified = identified, DuplicatesRemoved = duplicates, OutsideDateRange = outsideYears,
        CappedBeyondMaxResults = capped, ScreeningErrors = errors, Screened = screened,
    };

    [Fact]
    public void AnAbstractThatGivesIdentifiedAndScreenedMustGiveEveryRemovalBetweenThem()
    {
        var s = Stats(identified: 40, duplicates: 6, outsideYears: 3, capped: 0, errors: 0, screened: 31);

        string? problem = PrismaReviewEngine.AbstractCountsProblem("Of 40 records identified, 6 duplicates were removed and 31 were screened.", s);

        Assert.NotNull(problem);
        Assert.Contains("leaves out the records outside the year range (3)", problem);
        Assert.DoesNotContain("duplicates (6)", problem);
        Assert.Null(PrismaReviewEngine.AbstractCountsProblem("Of 40 records identified, 6 duplicates and 3 records outside the year range were removed, and 31 were screened.", s));
    }

    [Fact]
    public void EveryMissingRemovalIsNamed()
    {
        var s = Stats(identified: 50, duplicates: 4, outsideYears: 2, capped: 7, errors: 1, screened: 36);

        string? problem = PrismaReviewEngine.AbstractCountsProblem("We identified 50 records and screened 36.", s);

        Assert.Equal("the abstract gives the 50 records identified and the 36 screened but leaves out duplicates (4) and the records outside the year range (2) " +
                     "and the records over the per-source cap (7) and the records that could not be screened (1); give every removal between them, as the facts list them.", problem);
    }

    [Fact]
    public void AnAbstractWithoutBothCountsOrWithNothingRemovedIsLeftAlone()
    {
        var s = Stats(identified: 40, duplicates: 6, outsideYears: 3, capped: 0, errors: 0, screened: 31);

        Assert.Null(PrismaReviewEngine.AbstractCountsProblem("We screened 31 records and included 12 studies.", s));
        Assert.Null(PrismaReviewEngine.AbstractCountsProblem("We identified 40 records and included 12 studies.", s));
        Assert.Null(PrismaReviewEngine.AbstractCountsProblem("We identified 9 records and screened 9.", Stats(9, 0, 0, 0, 0, 9)));
        Assert.Null(PrismaReviewEngine.AbstractCountsProblem("Of the records found [40], 31 were screened.", s)); // a citation marker is not a count
    }

    [Fact]
    public async Task ARunWithARecordOutsideTheYearRangeGivesItInTheAbstract()
    {
        var model = new FakeChatService().RespondsWith(ReviewWriterTests.Respond);
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions { MaxConcurrentRuns = 1 })
        {
            WorkspaceRoot = _root,
            ChatFactory = _ => model,
            SourceFactory = _ => new PipelineTests.FakeSource(),
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        };
        var runId = Guid.NewGuid();

        // The fake source returns papers from 2024, 2025 and 2026; the 2024 one is outside the range. The query alone is
        // searched: with extra strings the source, short of its cap, would be asked again and return only duplicates (#562).
        await engine.RunReviewAsync(runId, new ReviewRequest("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 3,
            SelectedSources: new[] { "arxiv" }, YearFrom: 2025, YearTo: 2026, SearchStrings: Array.Empty<string>()));

        var state = engine.LoadState(runId)!;
        Assert.Equal(1, state.Stats.OutsideDateRange);
        List<string> prompts;
        lock (model.Prompts) prompts = model.Prompts.ToList();
        string front = prompts.First(p => p.Contains("You are writing the title, abstract, rationale and objectives"));
        Assert.Contains("Records identified: 3; no duplicates were found; removed because their publication year was outside the year range (2025 to 2026): 1; records screened: 2;", front);
        Assert.Contains("Wherever both the records identified and the records screened are given, every removal between them is given too", front);
        Assert.DoesNotContain(prompts, p => p.Contains("You are writing the title, abstract") && p.Contains("YOUR PREVIOUS ANSWER WAS REJECTED"));

        // Issue #1030: the counts open the abstract's results and are written in code, so they give the removal without a send-back.
        var report = System.Text.Json.JsonSerializer.Deserialize<PrismaReport>(File.ReadAllText(Path.Join(_root, runId.ToString("N"), "prisma-report.json")))!;
        Assert.Contains("Results: Of 3 records identified, 1 record outside the year range was removed, and 2 were screened.", report.AbstractItem);
        Assert.Contains("Eligible records were published from 2025 to 2026.", report.AbstractItem);
    }

    [Theory]
    [InlineData(0, 0, 0, 0, 0, 0, "The search identified no records. The review included no study.", "excluded: none.")]
    [InlineData(1, 0, 1, 1, 0, 0, "Of 1 record identified, no duplicates were found and 1 was screened. The review included 1 study, grouped into 1 theme.", "excluded: none.")]
    [InlineData(12, 2, 10, 4, 1, 0, "Of 12 records identified, 2 duplicates were removed, and 10 were screened. The review included 4 studies, grouped into 2 themes; 1 study was placed in no theme.", "excluded: 6.")]
    [InlineData(5, 1, 4, 0, 0, 0, "Of 5 records identified, 1 duplicate was removed, and 4 were screened. The review included no study.", "excluded: 4.")]
    [InlineData(12, 2, 10, 4, 0, 3, "Of 12 records identified, 2 duplicates and 3 records not peer reviewed were removed, and 7 were screened. The review included 4 studies, grouped into 2 themes.", "excluded: 3.")]
    public void TheCountsThatOpenTheResultsAreWrittenInCode(int identified, int duplicates, int screened, int included, int unplaced, int notPeerReviewed, string expected, string excludedFact)
    {
        var s = Stats(identified, duplicates, outsideYears: 0, capped: 0, errors: 0, screened);
        (s.Included, s.FailedPeerReviewCheck, s.Excluded) = (included, notPeerReviewed, screened - included - notPeerReviewed);

        string counts = AbstractFrame.CountsText(s, themes: included == 0 ? 0 : included == 1 ? 1 : 2, unplaced);

        Assert.Equal(expected, counts);
        Assert.Null(PrismaReviewEngine.AbstractCountsProblem(counts, s));
        Assert.Null(ReviewWriter.NumeralOpeningProblem(counts, "the abstract"));
        Assert.EndsWith($"records screened: {PrismaFlowCounts.ScreenedByModel(s)}; included: {included}; {excludedFact}", PrismaReviewEngine.RecordCountsFact(new ReviewState { Stats = s }));
    }

    [Theory]
    [InlineData(true, 0, "The search covered arXiv and OpenAlex on 2026-12-06 (UTC).", "No study was included, so none was appraised or synthesised.")]
    [InlineData(false, 1, "The search covered arXiv and OpenAlex; the day of the search was not recorded.", "appraised with the Mixed Methods Appraisal Tool (MMAT, 2018). The findings were synthesised thematically")]
    [InlineData(true, 3, "on 2026-12-06 (UTC).", "Records were eligible if they met the inclusion criterion “Agent architecture” and not the exclusion criterion “Agronomy”.")]
    public void TheMethodsAreWrittenInCodeAndAMissingSearchDayIsSaid(bool dated, int included, string sources, string rest)
    {
        string methods = AbstractFrame.MethodsText(new[] { "arXiv", "OpenAlex" }, dated ? new DateTime(2026, 12, 6) : null, chaining: false,
            "Agent architecture", "Agronomy.", 0, 0, peerReviewOnly: false, included, appraised: true, thematic: true);

        Assert.Contains(sources, methods);
        Assert.Contains(rest, methods);
        Assert.Contains("No database was searched.", AbstractFrame.MethodsText(Array.Empty<string>(), null, false, "", "", 0, 0, false, 0, false, false));
        Assert.Contains("set out in the methods", AbstractFrame.MethodsText(new[] { "arXiv" }, null, false, string.Join(" ", Enumerable.Repeat("word", 40)), "", 0, 0, false, 1, false, false));
        Assert.Contains("set out in the methods", AbstractFrame.MethodsText(new[] { "arXiv" }, null, false,
            "apply a knowledge graph, an ontology or a large language model to fault diagnosis, with a case study on industrial machinery, and measure or evaluate the outcome",
            "are not about fault diagnosis of industrial equipment, or do not measure or evaluate their outcome", 2015, 2025, false, 8, true, true));
    }

    [Fact]
    public void TheFrameAssemblesThePartsInPrismaOrderAndSplitsThemBackForTheSelfCheck()
    {
        var frame = new AbstractFrame(AbstractFrame.ObjectivesText("Map agent loop safety.", new[] { "How do agent loops recover?" }, "agent loops"),
            "The search covered arXiv on 2026-12-06 (UTC).", "Of 3 records identified, no duplicates were found and 3 were screened. The review included 2 studies.",
            AbstractFrame.FundingText(null), AbstractFrame.RegistrationText(protocol: true));
        string model = AbstractFrame.ModelText("Agents act alone.", "Supervisors recover faults.", "Evidence is thin.", "Oversight matters.");

        string text = frame.Assemble(model);

        Assert.Equal(new[] { "Background", "Objectives", "Methods", "Results", "Limitations", "Interpretation", "Funding", "Registration" },
            AbstractParts.Split(text).Select(p => p.Heading));
        Assert.Contains("Objectives: The objective set in the protocol was “Map agent loop safety”. It asked 1 research question: (RQ1) How do agent loops recover?", text);
        Assert.Contains("Results: Of 3 records identified, no duplicates were found and 3 were screened. The review included 2 studies. Supervisors recover faults.", text);
        Assert.Contains("Funding: To be completed by the authors.", text);
        Assert.True(AbstractChecklist.IsStructured(text));
        var (modelPart, codePart) = AbstractFrame.Written(text, frame.Counts);
        Assert.Equal("Agents act alone.\n\nSupervisors recover faults.\n\nEvidence is thin.\n\nOversight matters.", modelPart);
        Assert.Contains(frame.Counts, codePart);
        Assert.Equal(("Two studies.", ""), AbstractFrame.Written("Two studies.", frame.Counts));
        Assert.True(frame.ModelWordBudget >= AbstractFrame.MinModelWords);

        var run = frame with { Identified = 533, Screened = 276 };
        Assert.Equal("the findings give the 533 records identified and the 276 records screened again, but the counts written in code just before them already give them; "
            + "leave the counts out of the findings and start with what the studies found.",
            run.RepeatedCountsProblem("Of 533 records, 29 duplicates and 228 outside the year range were removed, leaving 276 screened, and one study was included."));
        var razaq = frame with { Included = 34, Themes = 6 };
        Assert.StartsWith("the findings give the 34 studies included and the 6 themes again", razaq.RepeatedCountsProblem("Agents act alone. The 34 studies formed six themes."));
        Assert.NotNull(razaq.RepeatedCountsProblem("The review included 34 studies on agents."));
        Assert.Null(razaq.RepeatedCountsProblem("Twelve of the 34 studies reported faster recovery."));
        Assert.Null(razaq.RepeatedCountsProblem("Six themes describe recovery."));
        Assert.StartsWith("the findings give the 1 study included again", (frame with { Included = 1 }).RepeatedCountsProblem("One study was included."));
        Assert.StartsWith("the findings give the 276 records screened again", run.RepeatedCountsProblem("Supervisors recover faults; 276 records were screened."));
        Assert.Null(run.RepeatedCountsProblem("Supervisors recover faults in 276 of the agent runs."));
        Assert.Null(run.RepeatedCountsProblem("Supervisors recover faults."));
        Assert.Null(frame.RepeatedCountsProblem("Of 3 records identified, 3 were screened."));
        const string results = "Machine learning models improved alert triage accuracy in security operations centres. Two studies tested playbooks.";
        Assert.Contains("Machine learning models improved alert triage",
            ReviewWriter.InterpretationRepeatsProblem(results, "Machine learning models improved alert triage accuracy across security operations centres."));
        Assert.Null(ReviewWriter.InterpretationRepeatsProblem(results, "Together, the studies suggest automation helps analysts but rests on small samples."));
        const string conclusion = "Automation may help security analysts triage alerts, but the evidence rests on small samples and short trials.";
        Assert.StartsWith("the interpretation says the conclusion's sentence",
            ReviewWriter.InterpretationRepeatsProblem(results, "Automation may help security analysts triage alerts, but evidence rests on small samples and short trials.", conclusion));
        Assert.Null(ReviewWriter.InterpretationRepeatsProblem(results, "Together, the studies suggest automation helps analysts but rests on small samples.", conclusion));
    }
}
