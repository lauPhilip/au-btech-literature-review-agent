using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The writing stages of a review (module design M8): the theme sections with their fill pass, the discussion and
/// the automated peer review with its revision, and the grounded outline written before them. A whole systematic review runs offline with a fake model that codes
/// the studies, builds the codebook and answers every writing prompt, and the prompts the writing stages sent are
/// compared, word for word, with the prompts the systematic review sent before the stages were shared
/// (Golden/systematic-writing-prompts.txt). The day of the search, which the abstract's methods give (issue #1030), is
/// blanked. Set UPDATE_GOLDEN=1 to write the file again after a deliberate change.
/// </summary>
public class ReviewWriterTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "writer-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private static string GoldenPath([CallerFilePath] string here = "") => Path.Join(Path.GetDirectoryName(here)!, "Golden", "systematic-writing-prompts.txt");

    /// <summary>
    /// The markers of the prompts the writing stages send. The grounded outline and the first draft are written only
    /// when the thematic synthesis or the front matter fails, so a run of the thematic path sends neither (checked below).
    /// </summary>
    private static readonly string[] WritingMarkers =
    {
        "You are writing one subsection of the Results",
        "You are revising one theme subsection",
        "You are writing the Discussion section",
        "You are writing the sections that follow the discussion of",
        "strict but constructive peer reviewer",
        "You are the author revising one section",
        "You are writing the title, abstract, rationale and objectives",
    };

    internal static string Respond(string prompt)
    {
        if (prompt.Contains("You are coding studies"))
        {
            var studies = Regex.Matches(prompt, @"STUDY \[(\d+)\][^\n]*\n(.*?)(?=STUDY \[|\z)", RegexOptions.Singleline).Select(m =>
            {
                int reference = int.Parse(m.Groups[1].Value);
                string block = m.Groups[2].Value;
                string finding = $"F{reference}.1";
                return block.Contains(finding + ":")
                    ? $$"""{"ref":{{reference}},"codes":[{"label":"fault recovery by supervisors","findings":["{{finding}}"],"quote":""}],"reason":""}"""
                    : $$"""{"ref":{{reference}},"codes":[{"label":"auditing agent actions","findings":[],"quote":"{{Regex.Match(block, @"Abstract: ([^\n]*)").Groups[1].Value.Trim()}}"}],"reason":""}""";
            });
            return $$"""{"studies":[{{string.Join(",", studies)}}]}""";
        }
        if (prompt.Contains("You are building the codebook"))
        {
            // With research questions, the one theme answers all of them; without, the answer is as before.
            var ids = Regex.Matches(prompt, @"^RQ(\d+): ", RegexOptions.Multiline).Select(m => $"\"RQ{m.Groups[1].Value}\"").Distinct().ToList();
            string questions = ids.Count == 0 ? "" : $",\"questions\":[{string.Join(",", ids)}]";
            return $$"""{"themes":[{"name":"Recovery and oversight","description":"How agent loops recover and are overseen.","codes":["C1","C2"]{{questions}}}],"unassigned":[]}""";
        }
        if (prompt.Contains("second, independent coder")) return """{"studies":[{"ref":1,"themes":["T1"]},{"ref":2,"themes":["T1"]}]}""";
        if (prompt.Contains("You are writing one subsection of the Results"))
            return """{"heading":"Recovery and oversight","text":"Agent loops recover from faults through supervisor checks [1]."}""";
        if (prompt.Contains("You are revising one theme subsection"))
            return """{"text":"Agent loops recover from faults through supervisor checks [1]. Governance layers audit agent actions [2]."}""";
        if (prompt.Contains("You are writing the Discussion section"))
            return """{"text":"Recovery and audits complement each other [1, 2]."}""";
        if (prompt.Contains("strict but constructive peer reviewer"))
            return """{"comments":[{"section":"synthesis-1","severity":"medium","issue":"Thin comparison.","suggestion":"Compare the two mechanisms."},{"section":"discussion","severity":"low","issue":"Short.","suggestion":"Expand."}]}""";
        if (prompt.Contains("You are the author revising one section"))
            return """{"text":"Agent loops recover from faults through supervisor checks [1], while governance layers audit agent actions [2]."}""";
        if (prompt.Contains("You are writing the title, abstract, rationale and objectives"))
            return """{"title":"Recovery and oversight in agent loops: a systematic review","abstract":"We screened the records and included 2 studies, grouped into 1 theme: agent loops recover from faults through supervisor checks, while governance layers audit agent actions.","background":"Agent loops act on tools and data without a person approving each step.","results":"Agent loops recover from faults through supervisor checks, while governance layers audit agent actions.","limitations":"Both studies were read from their abstracts only, so the evidence is thin.","interpretation":"Together, recovery and audits point to a layered way of keeping agent loops safe.","rationale":"Agent loops act on tools and data without a person approving each step [1], [2].","objectives":"To map how agent loops are kept safe."}""";
        return PipelineTests.Respond(prompt);
    }

    /// <summary>The prompts of the writing stages from one offline systematic review, in a fixed order.</summary>
    private async Task<(string Prompts, ReviewState State, PrismaReport Report)> RunAsync()
    {
        var model = new FakeChatService().RespondsWith(Respond);
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions { MaxConcurrentRuns = 1 })
        {
            WorkspaceRoot = _root,
            ChatFactory = _ => model,
            SourceFactory = _ => new PipelineTests.FakeSource(),
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        };
        var runId = Guid.NewGuid();
        await engine.RunReviewAsync(runId, new ReviewRequest("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 3, SelectedSources: new[] { "arxiv" }));

        List<string> prompts;
        lock (model.Prompts) prompts = model.Prompts.ToList();
        var sb = new StringBuilder();
        foreach (var marker in WritingMarkers)
            foreach (var prompt in prompts.Where(p => p.Contains(marker)).OrderBy(p => p, StringComparer.Ordinal))
                sb.Append("=== ").AppendLine(marker).AppendLine(prompt.Replace("\r\n", "\n"));
        var report = System.Text.Json.JsonSerializer.Deserialize<PrismaReport>(File.ReadAllText(Path.Join(_root, runId.ToString("N"), "prisma-report.json")))!;
        return (Regex.Replace(sb.ToString().Replace("\r\n", "\n"), @"\b\d{4}-\d{2}-\d{2}\b", "DATE"), engine.LoadState(runId)!, report);
    }

    [Fact]
    public async Task TheSystematicReviewSendsTheSameWritingPromptsAsBefore()
    {
        var (prompts, state, report) = await RunAsync();

        // The run went through every writing stage.
        foreach (var marker in WritingMarkers) Assert.Contains("=== " + marker, prompts);
        Assert.Empty(Directory.GetFiles(_root, "grounded-outline.txt", SearchOption.AllDirectories)); // no outline, so no first draft either
        Assert.NotNull(state.ThematicSynthesis);
        Assert.Null(state.ThematicSynthesis!.FallbackReason);
        Assert.Equal("added 1 of 1 uncited studies", Assert.Single(state.ThematicSynthesis.Coverage).FillPass);

        // The title, abstract and introduction come from the shared front-matter step, written last, and the
        // rationale's citation is checked like every other sentence.
        // Three records identified make a pilot search: the facts tell the abstract, and the title is renamed in code
        // (SearchAdequacy, pinned in ReportFallbackTests and the golden main.tex).
        Assert.StartsWith("Recovery and oversight in agent loops: a ", report.TitleItem);
        Assert.Contains("Search scope: this was a pilot run, not a comprehensive search", prompts);
        Assert.Contains("included 2 studies, grouped into 1 theme", report.AbstractItem);
        Assert.Equal("Agent loops act on tools and data without a person approving each step [1, 2].", report.RationaleItem);
        Assert.Contains("You are writing the title, abstract, rationale and objectives", prompts);
        Assert.Contains("Records identified: 3;", prompts); // the facts are counted in code
        Assert.Contains("included: 2; excluded: 1.", prompts);
        // Issue #146: the theme's writer and its fill pass both get the theme's own counts.
        Assert.Equal(2, Regex.Matches(prompts, "FACTS ABOUT THE STUDIES IN THIS THEME").Count);
        // The introduction names the designs of the studies it cites, so the front matter gets each study's design too.
        Assert.Contains("Evidence base (from the data extraction; name the design of a cited study only as given here): 2 studies;", prompts);
        Assert.Equal(6, state.Stats.CitationsChecked); // [1, 2] in the rationale, [1] and [2] in the revised section, [1, 2] in the discussion

        string path = GoldenPath();
        if (Environment.GetEnvironmentVariable("UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, prompts);
        }
        Assert.Equal(File.ReadAllText(path).Replace("\r\n", "\n"), prompts);
    }

    /// <summary>
    /// Answers like <see cref="Respond"/>, but holds a prompt of one kind of a pair until a prompt of the other kind has
    /// started (at most 5 s), and counts which kinds saw the other one while they were waiting.
    /// </summary>
    private sealed class PairedChat : Microsoft.SemanticKernel.ChatCompletion.IChatCompletionService
    {
        private readonly (string A, string B)[] _pairs;
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, TaskCompletionSource> _started = new();
        public System.Collections.Concurrent.ConcurrentDictionary<string, bool> SawOther { get; } = new();
        public PairedChat(params (string A, string B)[] pairs) => _pairs = pairs;
        public IReadOnlyDictionary<string, object?> Attributes { get; } = new Dictionary<string, object?>();

        private TaskCompletionSource Started(string marker) => _started.GetOrAdd(marker, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

        public async Task<IReadOnlyList<Microsoft.SemanticKernel.ChatMessageContent>> GetChatMessageContentsAsync(Microsoft.SemanticKernel.ChatCompletion.ChatHistory chatHistory,
            Microsoft.SemanticKernel.PromptExecutionSettings? executionSettings = null, Microsoft.SemanticKernel.Kernel? kernel = null, CancellationToken cancellationToken = default)
        {
            string prompt = string.Join("\n", chatHistory.Select(m => m.Content));
            foreach (var (a, b) in _pairs)
            {
                string? mine = prompt.Contains(a) ? a : prompt.Contains(b) ? b : null;
                if (mine == null) continue;
                Started(mine).TrySetResult();
                var other = Started(mine == a ? b : a).Task;
                if (await Task.WhenAny(other, Task.Delay(TimeSpan.FromSeconds(5), cancellationToken)) == other) SawOther[mine] = true;
            }
            return new[] { new Microsoft.SemanticKernel.ChatMessageContent(Microsoft.SemanticKernel.ChatCompletion.AuthorRole.Assistant, Respond(prompt)) { ModelId = "fake-model" } };
        }

        public IAsyncEnumerable<Microsoft.SemanticKernel.StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(Microsoft.SemanticKernel.ChatCompletion.ChatHistory chatHistory,
            Microsoft.SemanticKernel.PromptExecutionSettings? executionSettings = null, Microsoft.SemanticKernel.Kernel? kernel = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task IndependentWritingStepsRunAtTheSameTime()
    {
        // Each pair: neither step reads the other's output. Run one after the other, only the second of a pair would
        // find the first already started; run together, each finds the other.
        var pairs = new[]
        {
            ("second, independent coder", "You are writing one subsection of the Results"),
            // The front matter waits for the closing sections (issue #446); the artifact runs beside them.
            ("You are writing the sections that follow the discussion of", "You are turning the results of a systematic literature review"),
        };
        var chat = new PairedChat(pairs);
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions { MaxConcurrentRuns = 1 })
        {
            WorkspaceRoot = _root,
            ChatFactory = _ => chat,
            SourceFactory = _ => new PipelineTests.FakeSource(),
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        };
        var runId = Guid.NewGuid();
        await engine.RunReviewAsync(runId, new ReviewRequest("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 3, SelectedSources: new[] { "arxiv" }));

        foreach (var (a, b) in pairs)
        {
            Assert.True(chat.SawOther.ContainsKey(a), $"'{a}' did not run beside '{b}'");
            Assert.True(chat.SawOther.ContainsKey(b), $"'{b}' did not run beside '{a}'");
        }
        var state = engine.LoadState(runId)!;
        Assert.Null(state.ThematicSynthesis!.FallbackReason);
        Assert.NotNull(state.ThematicSynthesis.SecondCoding);
    }

    [Fact]
    public async Task AnotherKindOfReviewGetsItsOwnWordsAndTheSameChecks()
    {
        var evidence = new ReviewEvidence
        {
            SourceLabel = "SOURCE",
            Sources = new[]
            {
                new EvidenceSource { Reference = 1, ReferenceLine = "Ana (2025). Keeping context short. blog.example.org", Findings = new[] { new EvidenceFinding("F1.1", "Summarisation", "We keep a running summary.") } },
                new EvidenceSource { Reference = 2, ReferenceLine = "Bo (2026). Retrieval first. docs.example.org", Findings = new[] { new EvidenceFinding("F2.1", "Retrieval", "Fetch only what is needed.") } },
            },
            Themes = new[] { new EvidenceTheme { Id = "T1", Name = "Short contexts", Description = "Keeping the context small.", Sources = new[] { 1, 2 } } },
        };
        var profile = new WritingProfile { Review = "a grey literature review", ReviewShort = "a grey literature review", ResultsSection = "the results", Source = "source", Sources = "sources" };
        var model = new FakeChatService()
            .Returns("""{"heading":"Short contexts","text":"Sources keep a running summary [1]. One cites a source outside the list [7]."}""") // rejected: [7] is not in the list
            .Returns("""{"heading":"Short contexts","text":"Sources keep a running summary [1]."}""")
            .Returns("""{"text":"Sources keep a running summary [1] and fetch only what is needed [2]."}""");

        var (section, coverage) = await ReviewWriter.WriteThemeAsync(model, profile, "Map the practices", evidence, evidence.Themes[0], 1, referenceCount: 2);

        Assert.Contains("of a grey literature review", model.Prompts[0]);
        Assert.Contains("Cite every one of these sources at least once: [1], [2]", model.Prompts[0]);
        Assert.Contains("SOURCE [1]", model.Prompts[0]);
        Assert.DoesNotContain("PRISMA", model.Prompts[0]);
        Assert.DoesNotContain("studies", model.Prompts[0]);
        Assert.Contains("citation numbers 7 are not in the reference list", model.Prompts[1]);
        Assert.Contains("Integrate the sources [2]", model.Prompts[2]);
        Assert.Equal("Sources keep a running summary [1] and fetch only what is needed [2].", section!.Text);
        Assert.Equal("added 1 of 1 uncited sources", coverage.FillPass);
        Assert.Empty(coverage.NotCited);
    }

    [Fact]
    public async Task TheFrontMatterIsWrittenLastAndItsNumbersComeFromCode()
    {
        var evidence = new ReviewEvidence
        {
            Sources = new[]
            {
                new EvidenceSource { Reference = 1, ReferenceLine = "Ana (2025). Keeping context short." },
                new EvidenceSource { Reference = 2, ReferenceLine = "Bo (2026). Retrieval first." },
            },
        };
        var sections = new[] { new SynthesisSection { Field = "synthesis-1", Heading = "Short contexts", Text = "Summaries halve the tokens in 2 of the sources [1, 2]." } };
        var profile = new WritingProfile { Review = "a grey literature review", Sources = "sources" };
        var model = new FakeChatService()
            .Returns("""{"title":"Context engineering","abstract":"We reviewed 40 sources [1].","rationale":"Agents need context [1].","objectives":"To map practices."}""")
            .Returns("""{"title":"Context engineering","abstract":"We reviewed 40 sources.","rationale":"Agents need context [1].","objectives":"To map practices."}""")
            .Returns("""{"title":"Context engineering for agents: a grey literature review.","abstract":"We reviewed 25 sources; 2 of them show that summaries halve the tokens.","rationale":"Agents lose detail in long contexts [1, 2].","objectives":"To map the practices."}""");

        var front = await ReviewWriter.WriteFrontMatterAsync(model, profile, "context engineering", "Map the practices",
            "Sources found: 123. Included: 79. Extracted: 25.", sections, "Summaries help [1].", evidence.ReferenceLines(), referenceCount: 2);

        Assert.Contains("the abstract and objectives take no citations", model.Prompts[1]);
        Assert.Contains("the abstract uses 40, which is in neither the facts nor the results", model.Prompts[2]);
        Assert.Contains("of a grey literature review", model.Prompts[0]);
        Assert.Equal("Context engineering for agents: a grey literature review", front!.Title);
        Assert.Equal("Agents lose detail in long contexts [1, 2].", front.Rationale);
        Assert.Equal(new HashSet<string> { "3", "25", "1.5" }, ReviewWriter.NumbersIn("Of 3 runs [12], 25 sources, and 1.5 times."));
    }
    [Fact]
    public async Task ThePeerReviewRevisionSeesTheFactsAboutTheEvidenceBase()
    {
        // Issue #115: a revision of the discussion must describe the study designs as the extraction has them.
        const string facts = "2 studies; full text was read for 2 and only the abstract for 0; 0 are not empirical (position papers, system descriptions or reviews). " +
                             "Study designs, the complete list from the data extraction (describe the designs only as listed here): survey (2).";
        var evidence = new ReviewEvidence
        {
            Sources = new[]
            {
                new EvidenceSource { Reference = 1, ReferenceLine = "Ana (2025). Keeping context short." },
                new EvidenceSource { Reference = 2, ReferenceLine = "Bo (2026). Retrieval first." },
            },
            BaseFacts = facts,
        };
        var sections = new List<SynthesisSection> { new() { Field = "synthesis-1", Heading = "Short contexts", Text = "Summaries help [1]. Retrieval helps [2]." } };
        var model = new FakeChatService()
            .Returns("""{"comments":[{"section":"discussion","severity":"high","issue":"The designs are not named.","suggestion":"Say how the studies were done."}]}""")
            .Returns("""{"text":"Two surveys agree that short contexts help [1, 2]."}""");

        var (log, discussion) = await ReviewWriter.PeerReviewAsync(model, WritingProfile.Systematic, sections, "Short contexts help [1, 2].", evidence, referenceCount: 2, parallelism: 1);

        string revise = model.Prompts[1].Replace("\r\n", "\n");
        Assert.Contains("You are the author revising one section", revise);
        Assert.Contains("FACTS ABOUT THE EVIDENCE BASE (from the data extraction; do not change them, and describe the studies only as they say):\n" + facts, revise);
        Assert.Equal("Two surveys agree that short contexts help [1, 2].", discussion);
        Assert.True(Assert.Single(log.SectionRevisions).Applied);
    }
}
