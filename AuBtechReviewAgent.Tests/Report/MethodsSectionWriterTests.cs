using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

public class MethodsSectionWriterTests
{
    [Fact]
    public void SearchStrategyKeepsEveryQueryStringVerbatim()
    {
        var perspectives = new List<string>
        {
            "Agentic AI software frameworks",
            "multi-agent coordination fault tolerance",
            "agentic system orchestration design patterns",
        };

        string text = MethodsSectionWriter.SearchStrategy(perspectives[0], perspectives, 3, 2, 0);

        foreach (var p in perspectives) Assert.Contains($"\"{p}\"", text);
        Assert.Contains("At most 3 records from each source went on to screening", text);
        Assert.Contains("2 removed", text);
    }

    [Fact]
    public void ThePerSourceLimitSaysItCountsRecordsSentToScreening()
    {
        // Issue #150: "contributed at most 5 records in total" read as if it contradicted the flow diagram,
        // which counts every record identified, duplicates and records outside the years included.
        string withYears = MethodsSectionWriter.SearchStrategy("lego serious play", new[] { "lego serious play" }, 5, 4, 0,
            yearFrom: 2020, yearTo: 2026, outsideDateRange: 2);
        Assert.Contains("At most 5 records from each source went on to screening, across all search strings.", withYears);
        Assert.Contains("Duplicates and records outside the year range did not count towards this limit", withYears);
        Assert.DoesNotContain("in total across", withYears);

        string noYears = MethodsSectionWriter.SearchStrategy("lego serious play", new[] { "lego serious play" }, 1, 0, 0);
        Assert.Contains("At most 1 record from each source went on to screening", noYears);
        Assert.Contains("Duplicates did not count towards this limit", noYears);
    }

    [Fact]
    public void TheSearchTextNamesOnlyTheStringsThatRanAsInRun289a0d3e()
    {
        // Run 289a0d3e (#562): the text said all four strings ran against every source, but the last two never ran.
        var strings = new[] { "agentic AI software frameworks", "autonomous multi-agent system frameworks", "agent orchestration error recovery", "evaluating framework fault tolerance" };
        var yields = new[]
        {
            new SearchStringYield(strings[0], 6, 6, 5), new SearchStringYield(strings[1], 6, 6, 6),
            new SearchStringYield(strings[2], 0, 0, 0), new SearchStringYield(strings[3], 0, 0, 0),
        };
        string text = MethodsSectionWriter.SearchStrategy(strings[0], strings, 2, 1, 0, 2020, 2026, 1, yields: yields);

        Assert.DoesNotContain("run against every source", text);
        Assert.Contains("Of the additional search strings, \"autonomous multi-agent system frameworks\" was run against all 6 sources", text);
        string one = MethodsSectionWriter.SearchStrategy(strings[0], strings[..2], 2, 1, 0, yields: yields[..2]);
        Assert.Contains("The additional search string was run against all 6 sources.", one);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(one, "autonomous multi-agent")); // listed once, not quoted again (#1164)
        Assert.Contains("The search for \"autonomous multi-agent system frameworks\" failed at one of the 6 sources it was sent to; the search strategy table names it.",
            MethodsSectionWriter.SearchStrategy(strings[0], strings[..2], 2, 1, 0, yields: new[] { yields[0], yields[1] with { Failed = 1 } }));
        Assert.Contains("\"agent orchestration error recovery\" and \"evaluating framework fault tolerance\" were not run, because every source had already filled its cap", text);
        Assert.Contains("The first search string found 5 records, and the second added 6 not found by the first, so the last string that was run still added new records", text);
        Assert.Contains("Duplicates and records outside the year range did not count towards this limit", text);

        var partly = new[] { yields[0], yields[1], new SearchStringYield(strings[2], 2, 2, 2), yields[3] };
        Assert.Contains("\"agent orchestration error recovery\" was run against 2 of the 6 sources, as the others had already filled their cap",
            MethodsSectionWriter.SearchStrategy(strings[0], strings, 2, 1, 0, yields: partly));
    }

    [Fact]
    public void SelectionProcessNeverClaimsHumanScreening()
    {
        var stats = new ReviewStats { Screened = 5, Included = 4, Excluded = 1 };

        string text = MethodsSectionWriter.SelectionProcess(false, stats);

        Assert.Contains("No human reviewer took part in screening", text);
        Assert.DoesNotContain("manually", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Of 5 records screened, 4 were included and 1 excluded", text);
    }

    [Fact]
    public void EligibilityStatesPeerReviewFilterHonestly()
    {
        Assert.Contains("filter was disabled", MethodsSectionWriter.Eligibility("inc", "exc", false));
        Assert.Contains("filter was enabled", MethodsSectionWriter.Eligibility("inc", "exc", true));
    }

    [Fact]
    public void InformationSourcesListsOnlyWhatWasSearchedAndFlagsMissingKeys()
    {
        var logs = new List<PlatformSearchLog>
        {
            new() { SourceName = "arXiv API", Status = "Completed Successfully" },
        };

        string text = MethodsSectionWriter.InformationSources(
            new[] { "arXiv", "IEEE Xplore" }, new[] { "IEEE Xplore" }, logs, new DateTime(2026, 9, 25));

        Assert.Contains("searched on 2026-09-25 (UTC): arXiv.", text);
        Assert.Contains("IEEE Xplore was selected but could not be searched", text);
        Assert.DoesNotContain("Scopus", text);
    }

    [Fact]
    public void ProtocolHashChangesWithTheProtocol()
    {
        string a = MethodsSectionWriter.ComputeProtocolHash("q", "o", "i", "e", new[] { "q" }, new[] { "arxiv" }, 3, false);
        string b = MethodsSectionWriter.ComputeProtocolHash("q", "o", "i", "e", new[] { "q" }, new[] { "arxiv" }, 3, false);
        string c = MethodsSectionWriter.ComputeProtocolHash("q", "o", "i", "e", new[] { "q" }, new[] { "arxiv", "ieee" }, 3, false);

        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.Equal(8, a.Length);
    }

    [Fact]
    public void TheLimitationsOfTheReviewProcessAreWrittenFromWhatTheRunDid()
    {
        var state = new ReviewState
        {
            DualScreeningRequested = true, HumanScreeningReviewRequested = true, MaxResultsPerSource = 5, YearFrom = 2020, YearTo = 2026,
            UnavailableSources = new List<string> { "ieee" },
            Stats = new ReviewStats { DualScreened = 20, HumanReviewed = 4, Included = 8, FullTextRetrieved = 5 },
        };
        string text = MethodsSectionWriter.ReviewProcessLimitations(state, "mistral-small-latest (Mistral API)", "mistral-large-latest (Mistral API)");

        Assert.Contains("screened by the language model mistral-small-latest (Mistral API), twice with independent prompts, and a human reviewer checked 4 of the decisions.", text);
        Assert.Contains("Of the 8 included studies, 3 were read from their abstracts only", text);
        Assert.Contains("at most 5 records per source, published from 2020 to 2026.", text);
        Assert.Contains("IEEE Xplore could not be searched.", text);
        Assert.Contains("written by the language model mistral-large-latest (Mistral API);", text);

        // Issue #1183: a study with no text is not counted as read from its abstract, here or in the front-matter facts.
        state.Extractions.Add(new StudyExtraction { ReferenceNumber = 8, EvidenceBasis = StudyExtractor.NoText });
        text = MethodsSectionWriter.ReviewProcessLimitations(state, "m", "m");
        Assert.Contains("Of the 8 included studies, 2 were read from their abstracts only, because no open-access full text was found. One included study had neither an abstract nor an open-access full text, so nothing was read or extracted from it.", text);
        Assert.Equal("Included studies read in full text: 5 of 8; read from their abstracts only: 2. One has neither an abstract nor a full text, so nothing was read from it. Any count of the studies read from abstracts or in full must be these.",
            ReadingBasisText.FrontMatterFact(state));
    }

    [Fact]
    public void TheLimitationsOfTheReviewProcessSayWhenNoPersonCheckedAndNothingWasReadInFull()
    {
        var single = new ReviewState { MaxResultsPerSource = 3, Stats = new ReviewStats { Included = 1 } };
        string text = MethodsSectionWriter.ReviewProcessLimitations(single, "m", "m");
        Assert.Contains("screened by the language model m, and no human reviewer checked the decisions within the tool.", text);
        Assert.Contains("No open-access full text was found for the included study, so it was read from its abstract only.", text);
        Assert.DoesNotContain("published from", text);
        Assert.DoesNotContain("could not be searched", text);

        var all = new ReviewState { Stats = new ReviewStats { Included = 4, FullTextRetrieved = 4 } };
        Assert.Contains("All 4 included studies were read in full text.", MethodsSectionWriter.ReviewProcessLimitations(all, "m", "m"));
    }

    [Fact]
    public void OneRecordPerSourceIsSingularInTheLimitationsAndTheProtocol()
    {
        // Issue #119: "at most 1 records per source".
        var state = new ReviewState { MaxResultsPerSource = 1, Stats = new ReviewStats { Included = 1 } };
        string limits = MethodsSectionWriter.ReviewProcessLimitations(state, "m", "m");
        Assert.Contains("The search took at most 1 record per source.", limits);

        var request = new ReviewRequest("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 1,
            SelectedSources: new[] { "arxiv" });
        string protocol = ProtocolWriter.Write(Guid.NewGuid(), request, new[] { "arXiv" }, "m", new RunsOptions(), DateTime.UtcNow);
        Assert.Contains("- At most 1 record per source;", protocol);
        Assert.DoesNotContain("records per source", protocol);
        Assert.Contains("- Review objective: Map agent loop safety", protocol);

        // An optional field left empty says so, rather than ending on a blank (#1266).
        string bare = ProtocolWriter.Write(Guid.NewGuid(), request with { Objective = "", Exclusion = " " }, new[] { "arXiv" }, "m", new RunsOptions(), DateTime.UtcNow);
        Assert.Contains("- Review objective: none given", bare);
        Assert.Contains("- Exclusion: none given", bare);

        // The amendment marks the person's own query, which the model did not propose (#1288).
        string amendment = ProtocolWriter.Amendment(new[] { "Agent loops", "agent safety" }, DateTime.UtcNow, query: "agent loops");
        Assert.Contains("The extra search strings, listed after the search query, were proposed by the language model during the run.", amendment);
        Assert.Contains("- \"Agent loops\" (the search query)", amendment);
        Assert.Contains("- \"agent safety\"\n", amendment.ReplaceLineEndings("\n"));
        Assert.Contains("The extra search strings were proposed by the language model", ProtocolWriter.Amendment(new[] { "agent safety" }, DateTime.UtcNow, query: "agent loops"));
        Assert.Contains("saw the extra search strings, listed after the search query, before the run and approved or edited them",
            ProtocolWriter.Amendment(new[] { "agent loops", "agent safety" }, DateTime.UtcNow, reviewedByReviewer: true, query: "agent loops"));
    }

    [Theory]
    [InlineData(0, "In the theme subsections, no citation refers to a study not coded under that theme.")]
    [InlineData(1, "In the theme subsections, 1 citation refers to a study not coded under that theme and is flagged in the audit.")]
    [InlineData(3, "In the theme subsections, 3 citations refer to a study not coded under that theme and are flagged in the audit.")]
    public void TheCitationsOutsideAThemeAgreeWithTheirCount(int count, string expected)
    {
        string sentence = PrismaReviewEngine.OutsideThemeSentence(count);
        Assert.Equal(expected, sentence);
        Assert.Null(ReviewWriter.NumeralOpeningProblem(sentence, "the outside-theme sentence"));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, " The source metadata gives no year for 1 paper.")]
    [InlineData(2, " The source metadata gives no year for 2 papers.")]
    public void TheIncludedSetNamesThePapersWithNoYearInWords(int undated, string? expected)
    {
        var rows = new List<IncludedPaperMetricRow> { new() { Year = 2020, Category = "OpenAlex", VenueType = "Journals" }, new() { Year = 2022, Category = "OpenAlex", VenueType = "Journals" } };
        rows.AddRange(Enumerable.Range(0, undated).Select(_ => new IncludedPaperMetricRow { Year = 0, Category = "OpenAlex", VenueType = "Journals" }));
        string text = MethodsSectionWriter.IncludedSet(rows);
        if (expected == null) Assert.DoesNotContain("no year", text);
        else Assert.Contains(expected, text);
        Assert.Null(ReviewWriter.NumeralOpeningProblem(text, "the included set"));
    }

    [Fact]
    public void TheProtocolItemNamesTheResearchQuestionsOnlyWhenTheRunHasThem()
    {
        // Issue #121: section 7.1 left out the research questions.
        var created = new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc);
        string with = MethodsSectionWriter.Protocol("0123456789abcdef0123", created, hasResearchQuestions: true);
        Assert.Contains("Its protocol (search query, objective, research questions, eligibility criteria, sources, limits and screening set-up)", with);

        string without = MethodsSectionWriter.Protocol("0123456789abcdef0123", created);
        Assert.Contains("Its protocol (search query, objective, eligibility criteria, sources, limits and screening set-up)", without);
    }
}
