using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Runs the whole review pipeline offline: a fake source returns fixed papers and a fake model answers each
/// prompt type with canned JSON. Checks that the stages, the human review pause, the ledger, the citation
/// check and the archive all fit together.
/// </summary>
public class PipelineTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "pipeline-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        TestFolders.TryDelete(_root);
    }

    internal class FakeSource : IAcademicSource
    {
        private readonly List<AcademicPaper> _extra;
        public FakeSource(params AcademicPaper[] extra) => _extra = extra.ToList();
        public int Calls;
        public string SourceName => "Google Scholar Gateway";
        public Task<List<AcademicPaper>> FetchPapersAsync(string query, int maxResults = 5) { Interlocked.Increment(ref Calls); return Task.FromResult(new List<AcademicPaper>
        {
            new("SCHOLAR_a", "Agent loops for safe orchestration", "Agent loops recover from faults through supervisor checks.", "Published: 2025", new() { "Jane Doe" }, "Future Internet", "10.3390/fi1234567"),
            new("SCHOLAR_b", "Crop yields in wheat", "An agronomy study of wheat yields.", "Published: 2024", new() { "Ola Nordmann" }, "Field Crops Research"),
            new("SCHOLAR_c", "Agent governance layers", "Governance layers audit agent actions in production.", "Published: 2026", new() { "Kim Lee" }, "Proceedings of the Conference on Agents"),
        }.Concat(_extra).ToList()); } // returns all records whatever the cap, like an adapter that over-returns; the engine enforces the cap
        public IReadOnlyList<string> LastRawResponses => new[] { "{\"results\":3}" };
    }

    internal static string Respond(string prompt)
    {
        if (prompt.Contains("You are extracting data from one study"))
            return """{"studyType":"design science artefact with evaluation","method":{"value":"Supervisor checks","quote":"Agent loops recover from faults through supervisor checks."},"sample":{"value":"not reported","quote":""},"keyFindings":[{"value":"Loops recover from faults","quote":"Agent loops recover from faults through supervisor checks."}],"limitations":{"value":"not reported","quote":""},"appraisalCategory":"quantitative_descriptive","appraisal":[{"id":"4.1","answer":"yes","quote":"Agent loops recover from faults through supervisor checks."},{"id":"4.2","answer":"no","quote":"a sentence that is not in the paper at all, invented"}]}""";
        if (prompt.Contains("Propose exactly 3 additional")) return """{"perspectives":["agent orchestration safety","agent fault recovery"]}""";
        if (prompt.Contains("Evaluate the following academic paper"))
        {
            bool agent = Regex.IsMatch(prompt, @"- Title: Agent");
            return agent
                ? """{"decision":"Included","reasoning":"About agent architecture.","briefSummary":"An agent paper."}"""
                : """{"decision":"Excluded","reasoning":"Agronomy.","briefSummary":"A crop paper."}""";
        }
        if (prompt.Contains("grounded synthesis outline")) return """{"themes":[{"theme":"Loops","claims":[{"text":"Loops recover from faults","refs":[1]}]}]}""";
        if (prompt.Contains("elite academic meta-analyst"))
            return """{"titleItem":"Agent Loops: A Systematic Review","abstractItem":"We review 3 papers on agent loops.","rationaleItem":"Agents need safety.","objectivesItem":"To map agent loop safety.","biasAssessmentItem":"x","synthesisResultsItem":"Draft [1].","discussionItem":"Draft [1].","supportItem":"x","availabilityItem":"x"}""";
        if (prompt.Contains("rigorous academic copyeditor"))
        {
            var m = Regex.Match(prompt, @"ORIGINAL DRAFT:\s*(.*?)\s*TASK:", RegexOptions.Singleline);
            return m.Groups[1].Value.Trim();
        }
        if (prompt.Contains("Results & Synthesis section (Item 20a)"))
            return """{"synthesis":"Agent loops recover from faults through supervisor checks [1]. Governance layers audit agent actions [2].","discussion":"Loops and audits complement each other [1, 2]."}""";
        if (prompt.Contains("strict but constructive peer reviewer")) return """{"comments":[]}""";
        if (prompt.Contains("You are checking citations"))
        {
            // Quote the first 40 characters of excerpt E1 for every sentence.
            string e1 = Regex.Match(prompt, @"^E1: (.*)$", RegexOptions.Multiline).Groups[1].Value;
            int n = Regex.Matches(prompt, @"^S\d+: ", RegexOptions.Multiline).Count;
            var items = Enumerable.Range(1, n).Select(i => new { sentence = i, verdict = "supported", excerpt = "E1", quote = e1[..Math.Min(40, e1.Length)], reason = "ok" });
            return JsonSerializer.Serialize(new { results = items });
        }
        return "{}";
    }

    private PrismaReviewEngine Engine(int maxConcurrent = 3) => new("test-key", "", null, null, null, new RunsOptions { MaxConcurrentRuns = maxConcurrent })
    {
        WorkspaceRoot = _root,
        ChatFactory = _ => new FakeChatService().RespondsWith(Respond),
        SourceFactory = _ => new FakeSource(),
        FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
    };

    private static ReviewRequest Request(bool humanReview = false, bool blindSample = false) => new(
        "agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 3,
        SelectedSources: new[] { "arxiv" }, HumanScreeningReview: humanReview, BlindScreeningSample: blindSample);

    [Fact]
    public async Task FullRunProducesAConsistentLedgerCitationChecksAndArchive()
    {
        var engine = Engine();
        var runId = Guid.NewGuid();

        await engine.RunReviewAsync(runId, Request());

        var state = engine.LoadState(runId)!;
        Assert.Equal(RunStages.StageComplete, state.Stats.ProcessingStage);
        Assert.False(engine.IsRunActive(runId));
        Assert.Equal(2, state.Stats.Included);
        Assert.Equal(1, state.Stats.Excluded);
        Assert.True(PrismaFlowCounts.From(state).IsConsistent);
        Assert.Equal(new[] { 1, 2 }, state.SynthesizedRecords.Select(r => r.ReferenceNumber));
        Assert.Equal(4, state.Stats.CitationsChecked); // [1], [2], and [1, 2] counts twice
        Assert.Equal(4, state.Stats.CitationsSupported);

        Assert.NotNull(state.RunSettings);
        Assert.True(state.RunSettings!.LlmCalls > 5);
        Assert.Equal(0.0, state.RunSettings.StageTemperatures["screening"]);
        Assert.True(File.Exists(Path.Join(_root, runId.ToString("N"), "llm-calls.json")));

        byte[] zip = engine.GenerateWorkspaceArchiveFromDisk(runId);
        using var archive = new ZipArchive(new MemoryStream(zip));
        var names = archive.Entries.Select(e => e.FullName).ToList();
        foreach (var expected in new[] { "main.tex", "references.bib", "references.ris", "citation-audit.json", "llm-calls.json", "transparent-process.json", "prisma-report.json", "run-timeline.json" })
            Assert.Contains(expected, names);

        using var texReader = new StreamReader(archive.GetEntry("main.tex")!.Open());
        string tex = texReader.ReadToEnd();
        Assert.Contains("PRISMA 2020 flow diagram", tex);
        Assert.Contains(ReportHeadings.CitationCheck, tex);

        using var auditReader = new StreamReader(archive.GetEntry("citation-audit.json")!.Open());
        string audit = auditReader.ReadToEnd();
        Assert.Contains("\"SupportChecks\"", audit);

        // Dual screening: both prompts agree on all three records.
        Assert.Equal(3, state.Stats.DualScreened);
        Assert.Equal(0, state.Stats.ScreeningDisagreements);
        Assert.Equal(1.0, state.Stats.ScreeningKappa!.Value, 3);

        // Protocol written before the search, raw responses, extraction and a manifest that verifies.
        foreach (var expected in new[] { "protocol.md", "extraction.json", "manifest.json" })
            Assert.Contains(expected, names);
        Assert.Contains(names, n => n.StartsWith(PrismaReviewEngine.RawResponsesFolder + "/"));
        Assert.NotNull(state.ProtocolSha256);
        using var protocolReader = new StreamReader(archive.GetEntry("protocol.md")!.Open());
        string protocol = protocolReader.ReadToEnd();
        Assert.Contains("Amendment", protocol);
        Assert.Contains("\"agent fault recovery\"", protocol);

        var files = archive.Entries.Where(e => e.FullName != "manifest.json").ToDictionary(e => e.FullName, e =>
        {
            using var ms = new MemoryStream(); e.Open().CopyTo(ms); return ms.ToArray();
        });
        using var manifestReader = new StreamReader(archive.GetEntry("manifest.json")!.Open());
        string manifest = manifestReader.ReadToEnd();
        Assert.Empty(RunManifest.Verify(manifest, files));

        Assert.Equal(2, state.Extractions.Count);
        var appraisal = state.Extractions[0].Appraisal;
        Assert.Equal("yes", appraisal[0].Answer);
        Assert.Equal("cant_tell", appraisal[1].Answer); // "no" with a quote that is not in the paper
        Assert.Contains(@"\label{tab:A.2}", tex);
        Assert.Contains(ReportHeadings.Registration, tex);
        Assert.Contains("screened twice", File.ReadAllText(Path.Join(_root, runId.ToString("N"), "prisma-report.json")));
    }

    [Fact]
    public async Task MainTexPutsTheTablesOfTheStudiesInAnAppendixAfterTheReferences()
    {
        // Issue #139: Tables 3.1 to 3.3 became Tables A.1 to A.3 after the references. Section 3 keeps its
        // flow diagram and charts and points to the tables (PRISMA 2020 items 17 and 18); each note moves with its table.
        string tex = await ReviewPaperTests.SystematicMainTexAsync(_root);
        int At(string text) { int i = tex.IndexOf(text, StringComparison.Ordinal); Assert.True(i >= 0, $"main.tex has \"{text}\""); return i; }

        int section3 = At(@"\section{" + ReportHeadings.Studies + @"}");
        int results = At(@"\section{" + PaperLatex.Escape(ReportHeadings.Results) + "}");
        int references = At(@"\end{thebibliography}");
        int appendix = At(@"\section*{Appendix}");

        Assert.InRange(At(@"Table~\ref{tab:A.1} in the appendix lists each included study."), section3, results);
        Assert.InRange(At(@"Table~\ref{tab:A.3} the quality appraisal of each study with MMAT 2018."), section3, results);
        Assert.InRange(At("PRISMA 2020 flow diagram"), section3, results);
        Assert.InRange(At(@"\caption{" + ReportHeadings.Years + @"}"), section3, results);
        Assert.InRange(At(@"\caption{" + ReportHeadings.Venues + @"}"), section3, results);

        Assert.True(appendix > references, "the appendix comes after the references");
        int a1 = At(@"\caption{Included studies}\label{tab:A.1}");
        int a1Note = At(@"Table~\ref{tab:A.1} lists each included study with a short summary");
        int a2 = At(@"\caption{" + ReportHeadings.ExtractionTable + @"}\label{tab:A.2}");
        // The dagger is explained only when a value in Table A.2 carries one (issue #168).
        int a2End = tex.IndexOf(@"\end{tabularx}", a2, StringComparison.Ordinal);
        bool daggers = tex[a2..a2End].Contains(@"$^{\dagger}$", StringComparison.Ordinal);
        int a2Note = daggers ? At(@"$^{\dagger}$ The supporting quote given by the model was not found") : a2End;
        int a3 = At(@"\caption{" + ReportHeadings.AppraisalTable + @"}\label{tab:A.3}");
        Assert.True(appendix < a1 && a1 < a1Note && a1Note < a2 && a2 < a2Note && a2Note < a3, "the tables keep their order, each with its note");
        Assert.True(a3 < At(@"\end{document}"));
        Assert.DoesNotMatch(@"Table 3\.[123]", tex);

        // Issue #145: A.3's title fits on the page and its key is in the note under the table. Since #537 a table's
        // number comes from its \caption, not from a bold row, and the appendix numbers them A.1, A.2, ...
        Assert.True(At(PrismaReviewEngine.AppraisalTableKey.Replace(" ? ", " {?} ")) > a3, "the key to Table A.3 is in the note under it");
        Assert.Contains(@"\renewcommand{\thetable}{A.\arabic{table}}", tex);
        Assert.DoesNotContain(@"\textbf{Table A.", tex);
    }

    [Fact]
    public async Task RunPausesForTheHumanReviewAndAppliesIt()
    {
        var engine = Engine();
        var runId = Guid.NewGuid();
        var run = engine.RunReviewAsync(runId, Request(humanReview: true));

        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!engine.IsAwaitingScreeningReview(runId) && DateTime.UtcNow < deadline) await Task.Delay(20);
        Assert.True(engine.IsAwaitingScreeningReview(runId));
        Assert.Equal(RunStages.StageAwaitingReview, engine.LoadState(runId)!.Stats.ProcessingStage);

        // Reviewer excludes one of the model's two inclusions.
        Assert.True(engine.SubmitScreeningReview(runId, new[]
        {
            new ScreeningOverride("SCHOLAR_a", "Included", null),
            new ScreeningOverride("SCHOLAR_c", "Excluded", "Not about loops"),
        }));
        await run.WaitAsync(TimeSpan.FromSeconds(30));

        var state = engine.LoadState(runId)!;
        Assert.Equal(RunStages.StageComplete, state.Stats.ProcessingStage);
        Assert.Equal(1, state.Stats.Included);
        Assert.Equal(2, state.Stats.HumanReviewed);
        Assert.Equal(1, state.Stats.HumanOverrides);
        Assert.Single(state.SynthesizedRecords);
        Assert.Contains("changed 1", state.HumanScreeningReviewOutcome);
        Assert.True(PrismaFlowCounts.From(state).IsConsistent);

        var report = File.ReadAllText(Path.Join(_root, runId.ToString("N"), "prisma-report.json"));
        Assert.Contains("A human reviewer then checked 2", report);
    }

    [Fact]
    public async Task RunPausesForTheBlindSampleScoresItAndAppliesTheSettlement()
    {
        var engine = Engine();
        var runId = Guid.NewGuid();
        var run = engine.RunReviewAsync(runId, Request(blindSample: true));

        async Task WaitForGate(bool scored)
        {
            bool Ready() => engine.IsAwaitingScreeningReview(runId) && engine.LoadState(runId)?.BlindSample?.Scored == scored;
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (!Ready() && DateTime.UtcNow < deadline) await Task.Delay(20);
            Assert.True(Ready());
        }

        await WaitForGate(scored: false);
        var drawn = engine.LoadState(runId)!.BlindSample!;
        Assert.Equal(new[] { "SCHOLAR_a", "SCHOLAR_b", "SCHOLAR_c" }, drawn.PaperIds.Order());
        Assert.False(drawn.Scored);
        Assert.True(engine.SubmitScreeningReview(runId, new[]
        {
            new ScreeningOverride("SCHOLAR_a", "Included", null),
            new ScreeningOverride("SCHOLAR_b", "Excluded", ExclusionReasons.OffTopic),
            new ScreeningOverride("SCHOLAR_c", "Excluded", ExclusionReasons.InclusionNotMet),
        }));
        await WaitForGate(scored: true);
        Assert.True(engine.SubmitScreeningReview(runId, new[] { new ScreeningOverride("SCHOLAR_c", "Excluded", "Not about loops") }));
        await run.WaitAsync(TimeSpan.FromSeconds(30));

        var state = engine.LoadState(runId)!;
        var sample = state.BlindSample!;
        Assert.Equal(RunStages.StageComplete, state.Stats.ProcessingStage);
        Assert.Equal(2, sample.Agreed);
        Assert.Equal(3, sample.Rows.Count);
        Assert.NotNull(sample.Kappa);
        Assert.True(sample.Resolved);
        Assert.Equal(BlindScreeningSample.ByPerson, sample.Rows.Single(r => r.PaperId == "SCHOLAR_c").ResolvedBy);
        Assert.Equal(1, state.Stats.Included);
        Assert.Equal(0, state.Stats.HumanReviewed);
        Assert.True(PrismaFlowCounts.From(state).IsConsistent);

        var report = File.ReadAllText(Path.Join(_root, runId.ToString("N"), "prisma-report.json"));
        Assert.Contains("blind random sample of 3 of the 3 screened records", report);
        Assert.Contains($"seed {TargetedSecondScreening.SeedOf(runId)}", report);
        Assert.Contains("agreed on 2 of 3 records (Cohen", report);
        Assert.Contains("decision stood for 1, which changed the final decision", report);
    }

    [Fact]
    public async Task RunsBeyondTheLimitWaitAndStillFinish()
    {
        var engine = Engine(maxConcurrent: 1);
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToList();

        await Task.WhenAll(ids.Select(id => engine.RunReviewAsync(id, Request())));

        foreach (var id in ids)
            Assert.Equal(RunStages.StageComplete, engine.LoadState(id)!.Stats.ProcessingStage);
    }

    [Fact]
    public void UnfinishedRunsAreMarkedInterruptedAtStartup()
    {
        var engine = Engine();
        var runId = Guid.NewGuid();
        Directory.CreateDirectory(Path.Join(_root, runId.ToString("N")));
        var state = new ReviewState();
        state.Stats.ProcessingStage = RunStages.StageScreening;
        File.WriteAllText(Path.Join(_root, runId.ToString("N"), "transparent-process.json"), JsonSerializer.Serialize(state));

        Assert.Equal(1, engine.MarkInterruptedRuns());
        Assert.Equal(RunStages.StageInterrupted, engine.LoadState(runId)!.Stats.ProcessingStage);
        Assert.Equal(0, engine.MarkInterruptedRuns());
    }
}
