using System.Text.RegularExpressions;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Pins down the screening stage as it is: the exact cache keys of a search answer and of both screenings, how
/// two screenings are combined into one ledger line, the third reading that settles a disagreement (#1138), the
/// peer-review filter, a failed screening call, the parts of the screening prompt, and a rapid run's targeted second
/// screening with its kappa fallback (decision 0021).
/// </summary>
public class ScreeningOutcomeTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "screening-" + Guid.NewGuid().ToString("N"));
    public void Dispose() => TestFolders.TryDelete(_root);

    private const string Inclusion = "Agent architecture";
    private const string Exclusion = "Agronomy";

    private PrismaReviewEngine Engine(Func<string, string> respond, IAcademicSource? source = null, ReviewCache? cache = null, ReviewModulesOptions? modules = null) =>
        new("test-key", "", null, null, null, new RunsOptions())
        {
            Modules = modules ?? new(),
            WorkspaceRoot = Path.Join(_root, "runs"),
            ChatFactory = _ => new FakeChatService().RespondsWith(respond),
            SourceFactory = _ => source ?? new PipelineTests.FakeSource(),
            Cache = cache ?? ReviewCache.Disabled,
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        };

    private static ReviewRequest Request(bool peerReviewOnly = false, int cap = 3) => new("agent loops", "Map agent loop safety", Inclusion, Exclusion, cap,
        PeerReviewOnly: peerReviewOnly, SelectedSources: new[] { "arxiv" }, SearchStrings: Array.Empty<string>());

    private static string Title(string prompt) => Regex.Match(prompt, @"- Title: (.*)").Groups[1].Value.Trim();
    private static bool Second(string prompt) => prompt.Contains("SECOND, INDEPENDENT screener");

    private static async Task<ReviewState> Run(PrismaReviewEngine engine, ReviewRequest request)
    {
        var runId = Guid.NewGuid();
        await engine.RunReviewAsync(runId, request);
        return engine.LoadState(runId)!;
    }

    [Fact]
    public async Task CachedAnswersAreFoundUnderTheExactKeys()
    {
        var cache = new ReviewCache(new CacheOptions { Folder = Path.Join(_root, "cache") }, _root);
        var paper = new AcademicPaper("CACHED_1", "Agent cached paper", "An abstract about agents.", "Published: 2025", new() { "Jane Doe", "Kim Lee" }, "Future Internet");
        cache.Set("search", ReviewCache.Key("search-v1", "Google Scholar Gateway", "agent loops", "1"),
            new { Papers = new List<AcademicPaper> { paper }, Raw = new List<string> { "{\"cached\":true}" } });
        string ScreeningKey(string screener, string model) => ReviewCache.Key(PrismaReviewEngine.ScreeningPromptVersion, PrismaReviewEngine.ScreeningTemplateSha256(screener == "second"), screener, model, Inclusion, Exclusion, SubjectCheck.ReviewSubject(null, "agent loops"),
            paper.Title, paper.Abstract, paper.JournalSource, paper.PublishedDate, "Jane Doe;Kim Lee");
        cache.Set("screening", ScreeningKey("first", "mistral-large-latest"),
            new ScreeningAnswer { Decision = "Included", Reasoning = "cached first", BriefSummary = "cached", Confidence = "high" });
        cache.Set("screening", ScreeningKey("second", "mistral-large-latest"),
            new ScreeningAnswer { Decision = "Included", Reasoning = "cached second", BriefSummary = "cached 2", Confidence = "medium" });

        var source = new PipelineTests.FakeSource();
        // A cap of 1: the one cached record fills it, so there is no top-up search that would go to the source.
        var state = await Run(Engine(PipelineTests.Respond, source, cache), Request(cap: 1));

        Assert.Equal(0, source.Calls);
        Assert.True(state.SearchLogs.Single().FromCache);
        var log = state.Phases.Screening.Single();
        Assert.Equal(("CACHED_1", "Included", "cached first", "cached second", "cached", "medium"), (log.PaperId, log.Decision, log.Reasoning, log.SecondReasoning, log.BriefSummary, log.Confidence));
        Assert.True(log.FromCache);
        Assert.Equal(3, state.Stats.CacheHits); // the search answer and both screenings
    }

    [Fact]
    public async Task TwoScreeningsAreCombinedIntoOneLedgerLine()
    {
        string Respond(string prompt)
        {
            if (!prompt.Contains("Evaluate the following academic paper")) return PipelineTests.Respond(prompt);
            if (prompt.Contains("THIRD READING"))
                return """{"decision":"Excluded","reasoning":"A review of other studies.","briefSummary":"G3","confidence":"medium","exclusionReason":"exclusion-matched"}""";
            bool second = Second(prompt);
            return Title(prompt) switch
            {
                "Agent loops for safe orchestration" => $$"""{"decision":"Included","reasoning":"R{{(second ? 2 : 1)}}","briefSummary":"S","confidence":"{{(second ? "medium" : "high")}}"}""",
                "Crop yields in wheat" => """{"decision":"Excluded","reasoning":"Crops.","briefSummary":"C","confidence":"high"}""",
                _ => second ? """{"decision":"Excluded","reasoning":"No.","briefSummary":"G2","confidence":"high","exclusionReason":"off-topic"}"""
                            : """{"decision":"Included","reasoning":"Yes.","briefSummary":"G","confidence":"high"}""",
            };
        }

        var state = await Run(Engine(Respond), Request());
        var logs = state.Phases.Screening.ToDictionary(l => l.PaperId);

        var loops = logs["SCHOLAR_a"];
        Assert.Equal(("Included", "R1", "Included", "R2", "medium", false), (loops.Decision, loops.Reasoning, loops.SecondDecision, loops.SecondReasoning, loops.Confidence, loops.Uncertain));
        Assert.Null(loops.ExclusionReason);

        var crops = logs["SCHOLAR_b"];
        Assert.Equal(("Excluded", ExclusionReasons.Unspecified, "C"), (crops.Decision, crops.ExclusionReason, crops.BriefSummary));

        var governance = logs["SCHOLAR_c"];
        Assert.Equal("Excluded", governance.Decision);
        Assert.Equal("The two independent screenings disagreed (first: Included, second: Excluded); a third reading against the criteria decided Excluded, and the record is flagged for human attention. Third reading: A review of other studies.", governance.Reasoning);
        Assert.Equal(("Excluded", "A review of other studies.", "medium"), (governance.ThirdDecision, governance.ThirdReasoning, governance.Confidence));
        Assert.True(governance.Uncertain);
        Assert.Equal(ExclusionReasons.ExclusionMatched, governance.ExclusionReason);
        Assert.Null(loops.ThirdDecision);

        Assert.Equal((3, 1, 2, 3, 1, 1), (state.Stats.Screened, state.Stats.Included, state.Stats.Excluded, state.Stats.DualScreened, state.Stats.ScreeningDisagreements, state.Stats.UncertainDecisions));
        Assert.Equal((1, 1), (state.Stats.ThirdReadings, state.Stats.ThirdReadingExclusions));
        Assert.All(state.Phases.Screening, l => Assert.Equal(PrismaReviewEngine.OriginDatabase, l.Origin));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARapidRunScreensTwiceOnlyTheTargetsAndTheAuditUnlessTheAuditDisagrees(bool secondIncludesWheat)
    {
        string Respond(string prompt)
        {
            if (!prompt.Contains("Evaluate the following academic paper") || prompt.Contains("THIRD READING")) return PipelineTests.Respond(prompt);
            bool include = Title(prompt).StartsWith("Agent") || (secondIncludesWheat && Second(prompt) && Title(prompt).StartsWith("Wheat"));
            return include ? """{"decision":"Included","reasoning":"Agents.","briefSummary":"A","confidence":"high"}"""
                           : """{"decision":"Excluded","reasoning":"Crops.","briefSummary":"C","confidence":"high","exclusionReason":"off-topic"}""";
        }
        var wheat = Enumerable.Range(1, 22).Select(n => new AcademicPaper($"WHEAT_{n}", $"Wheat study {n}", "Wheat yields in a field trial.", "Published: 2024", new() { "Ola Nordmann" }, "Field Crops Research")).ToArray();
        var request = Request(cap: RapidProfile.MaxRecordsPerSource) with { Method = RapidProfile.Key, SelectedSources = new[] { "arxiv", "openalex" }, YearFrom = 2020, YearTo = 2026, YearReason = "Agent loops took off after 2020." };

        var runId = Guid.NewGuid();
        var engine = Engine(Respond, new PipelineTests.FakeSource(wheat), modules: new() { Preview = { RapidProfile.Key } });
        await engine.RunReviewAsync(runId, request);
        var state = engine.LoadState(runId)!;
        var t = state.TargetedScreening!;
        var logs = state.Phases.Screening;

        Assert.Equal((25, 2, 0, 0, 10), (t.Screened, t.ForIncluded, t.ForUncertain, t.ForFlagged, t.Audit));
        Assert.Equal(TargetedSecondScreening.SeedOf(runId), t.Seed);
        Assert.Equal(TargetedSecondScreening.AuditSample(t.Seed, logs.Select(l => l.PaperId)).OrderBy(id => id), logs.Where(l => l.AuditSample == true).Select(l => l.PaperId).OrderBy(id => id));
        Assert.All(logs.Where(l => l.PaperId.StartsWith("SCHOLAR_") && l.PaperId != "SCHOLAR_b"), l => Assert.Equal(TargetedSecondScreening.Included, l.SecondReason));
        Assert.Equal(10, t.AuditPairs);
        Assert.Equal(secondIncludesWheat, t.EveryRecordTwice);
        Assert.Equal(secondIncludesWheat ? 25 : 2 + t.AuditOnly, t.ScreenedTwice);
        Assert.Equal((t.ScreenedTwice, t.Once), (state.Stats.DualScreened, logs.Count(l => l.SecondDecision == null)));
        if (secondIncludesWheat) Assert.True(t.AuditKappa < RapidProfile.KappaForSingleScreening && state.Stats.ScreeningKappa < RapidProfile.KappaForSingleScreening);
        else Assert.Equal((1.0, 1.0, 0), (t.AuditKappa, state.Stats.ScreeningKappa, state.Stats.ScreeningDisagreements));
        Assert.Equal((2, 23), (state.Stats.Included, state.Stats.Excluded));
    }

    [Fact]
    public async Task TheFilterExcludesRecordsThatAreNotPeerReviewed()
    {
        int asked = 0;
        string Respond(string prompt)
        {
            if (!prompt.Contains("has undergone formal peer review")) return PipelineTests.Respond(prompt);
            Interlocked.Increment(ref asked);
            return prompt.Contains("Crop yields") || prompt.Contains("SOAR") ? """{"isPeerReviewed":false}""" : """{"isPeerReviewed":true}""";
        }
        var source = new PipelineTests.FakeSource(
            new AcademicPaper("http://arxiv.org/abs/2304.04780v1", "Testing SOAR tools in use", "Agent playbooks are tested in a SOC.", "Published: 2023",
                new() { "S. Bridges" }, "Computers & Security 2023", "10.1016/j.cose.2023.103201"),
            new AcademicPaper("http://arxiv.org/abs/2505.06701v1", "RuleGenie: SIEM agent rule optimisation", "Agent rules for SIEM.", "Published: 2025",
                new() { "A. Author" }, "arXiv Preprint Repository (arXiv:2505.06701v1)", "10.48550/arXiv.2505.06701"));

        var state = await Run(Engine(Respond, source), Request(peerReviewOnly: true, cap: 5));
        var crop = state.Phases.Screening.Single(l => l.PaperId == "SCHOLAR_b");

        Assert.Equal("Excluded", crop.Decision);
        Assert.StartsWith("Excluded during post-retrieval pre-screening: Document was classified as an un-reviewed preprint", crop.Reasoning);
        Assert.Equal(("N/A", ExclusionReasons.NotPeerReviewed), (crop.BriefSummary, crop.ExclusionReason));
        Assert.Null(crop.SecondDecision);
        Assert.NotEqual(ExclusionReasons.NotPeerReviewed, state.Phases.Screening.Single(l => l.PaperId.EndsWith("2304.04780v1")).ExclusionReason);
        Assert.Equal(ExclusionReasons.NotPeerReviewed, state.Phases.Screening.Single(l => l.PaperId.EndsWith("2505.06701v1")).ExclusionReason);
        Assert.Equal((2, 3, 5), (state.Stats.FailedPeerReviewCheck, state.Stats.PassedPeerReviewCheck, state.Stats.Screened));
        Assert.Equal(2, asked);
    }

    [Fact]
    public async Task AFailedScreeningIsLoggedAsNotScreened()
    {
        string Respond(string prompt) => prompt.Contains("Evaluate the following academic paper") && Title(prompt) == "Crop yields in wheat"
            ? "not json at all" : PipelineTests.Respond(prompt);

        var state = await Run(Engine(Respond), Request());
        var crop = state.Phases.Screening.Single(l => l.PaperId == "SCHOLAR_b");

        Assert.Equal(("Error", "N/A"), (crop.Decision, crop.BriefSummary));
        Assert.StartsWith("Not screened: the model call failed (", crop.Reasoning);
        Assert.Equal((1, 2, 2), (state.Stats.ScreeningErrors, state.Stats.Screened, state.Stats.Included));
    }

    [Fact]
    public async Task ThePromptHoldsTheRecordTheStepsAndTheAnswerFormat()
    {
        var prompts = new List<string>();
        var chat = new FakeChatService().RespondsWith(p => { prompts.Add(p); return """{"decision":"Included","reasoning":"r","briefSummary":"s"}"""; });
        var paper = new AcademicPaper("X", "Agent loops", "", "Published: 2025", new() { "Jane Doe", "Kim Lee" }, "Future Internet");

        var answer = await PrismaReviewEngine.ScreenPaperAsync(chat, paper, "inc", "exc");
        await PrismaReviewEngine.ScreenPaperAsync(chat, paper with { Abstract = "About agents." }, "inc", "exc", secondScreener: true);
        string thirdReading = ThirdReading.Block(new ScreeningAnswer { Decision = "Included", Reasoning = "Yes." },
            new ScreeningAnswer { Decision = "Excluded", Reasoning = "A review.", ExclusionReason = ExclusionReasons.ExclusionMatched });
        await PrismaReviewEngine.ScreenPaperAsync(chat, paper with { Abstract = "About agents." }, "inc", "exc", thirdReading: thirdReading);

        Assert.Equal(("Included", "r", "s"), (answer.Decision, answer.Reasoning, answer.BriefSummary));
        string first = prompts[0], second = prompts[1];
        Assert.StartsWith("Evaluate the following academic paper against the provided systematically structured PRISMA parameters.", first);
        Assert.Contains("- Inclusion Thresholds: inc", first);
        Assert.Contains("- Exclusion Thresholds: exc", first);
        Assert.Contains("- Authors: Jane Doe, Kim Lee", first);
        Assert.Contains("- Abstract: (none: this record has no abstract)", first);
        Assert.Contains("THIS RECORD HAS NO ABSTRACT. Judge it on the title and venue only", first);
        Assert.Contains(PrismaReviewEngine.ScreeningProcedure(false).Trim(), first);
        Assert.Contains(PrismaReviewEngine.ScreeningAnswerFormat.Trim(), first);
        Assert.Contains("(The reference string is built separately from the source metadata - do not write one.)", first);

        Assert.Contains("- Abstract: About agents.", second);
        Assert.DoesNotContain("THIS RECORD HAS NO ABSTRACT", second);
        Assert.Contains(PrismaReviewEngine.ScreeningProcedure(true).Trim(), second);

        string third = prompts[2];
        Assert.DoesNotContain("THIRD READING", first);
        Assert.StartsWith(PrismaReviewEngine.ScreeningPrompt(paper with { Abstract = "About agents." }, "inc", "exc", false), third);
        Assert.EndsWith(thirdReading, third);
        Assert.Contains("First screening: Included. Yes.\nSecond screening: Excluded (exclusion-matched). A review.", third);
    }
}
