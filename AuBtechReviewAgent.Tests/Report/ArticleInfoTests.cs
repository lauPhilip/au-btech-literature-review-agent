using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The printed report's front page (wiki page 06): keywords derived in code, the article-info facts from the run's
/// files, the running header's CSS and the reference to cite. It has a journal's layout but no journal's identity.
/// </summary>
public class ArticleInfoTests
{
    public static TheoryData<string, string[], string[], string[]> TopicsThemesAndStrings => new()
    {
        {
            "agentic AI software frameworks",
            new[] { "agentic AI software frameworks", "autonomous agent orchestration platforms", "fault-tolerant multi-agent architectures" },
            new[] { "Defect Reduction and Compliance", "Scenario Handling and Evaluation" },
            new[] { "agentic AI software frameworks", "defect reduction and compliance", "scenario handling and evaluation", "fault-tolerant multi-agent architectures" }
        },
        {
            "large language models and knowledge graphs for fault diagnosis in industry",
            new[] { "large language models and knowledge graphs for fault diagnosis in industry" },
            new[] { "LLM-KG Integration for Enhanced Fault Diagnosis", "Multi-Source Data Integration via KGs and LLMs", "Model Architectures and Performance Optimization" },
            new[] { "large language models", "knowledge graphs", "fault diagnosis", "LLM-KG integration", "multi-source data integration", "model architectures and performance optimization" }
        },
        {
            "AI-based automated algorithm discovery with reinforcement learning, large language models or evolutionary search",
            new[] { "AI-based automated algorithm discovery with reinforcement learning, large language models or evolutionary search" },
            new[] { "AI Algorithm Discovery Pipeline" },
            new[] { "AI-based automated algorithm discovery", "large language models", "evolutionary search", "AI algorithm discovery pipeline", "reinforcement learning" }
        },
        {
            "memory for LLM agents",
            Array.Empty<string>(),
            new[] { "Agent Memory: Retrieval, Summaries and Long Conversations", "Tool Use and Planning and Memory Safety in Agents" },
            new[] { "memory for LLM agents", "agent memory", "tool use", "planning", "memory safety" }
        },
        {
            "fault diagnosis with knowledge graphs",
            new[] { "diagnosis", "graph construction methods" },
            new[] { "Zero-shot and Few-shot Limitations of Fault Diagnosis Models Today", "Graph Construction", "Maintenance Logs", "Plant Operators" },
            new[] { "fault diagnosis with knowledge graphs", "graph construction methods", "maintenance logs", "plant operators" }
        },
    };

    [Theory]
    [MemberData(nameof(TopicsThemesAndStrings))]
    public void KeywordsTakeTheTopicThenThemesAndSearchPhrasesInTurn(string topic, string[] searchStrings, string[] themes, string[] expected)
    {
        var keywords = ArticleKeywords.From(topic, searchStrings, themes);

        Assert.Equal(expected, keywords);
        Assert.InRange(keywords.Count, ArticleKeywords.Min, ArticleKeywords.Max);
    }

    [Fact]
    public void TheSubjectIsAlwaysAKeywordAndThemeNamesOfAnyReviewAreNot()
    {
        // Issue #1301, Kozak rerun 233c16bb: the keywords were three, two of them theme names, and none named the tractors.
        // Issue #1491, Kozak run 4cbfe991: "willingness to pay electric tractors" gave the keyword "pay electric tractors".
        const string topic = "economic feasibility and farmers' adoption of battery electric tractors";
        var kozak = ArticleKeywords.From(topic, new[] { topic, "battery-powered tractor cost competitiveness", "willingness to pay electric tractors" },
            new[] { "Economic Feasibility", "Economic Competitiveness Conditions", "Adoption Barriers and Motivations" });
        Assert.Contains("battery electric tractors", kozak);
        Assert.DoesNotContain("economic competitiveness conditions", kozak);
        Assert.DoesNotContain(kozak, k => k.Contains("barriers") || k.StartsWith("pay"));

        // El-Attar: the search string's parts are concepts a reader can search on; a generic theme title is not.
        var elAttar = ArticleKeywords.From("AI in SIEM and SOAR", new[] { "artificial intelligence in SIEM and SOAR for security operations centers" },
            new[] { "Evaluation and Challenges of AI-SIEM-SOAR", "Alert Triage" });
        Assert.Equal(new[] { "AI in SIEM and SOAR", "artificial intelligence", "security operations centers", "alert triage" }, elAttar);
    }

    [Fact]
    public void AThemeNameIsLoweredAsAWholeKeepingItsAcronyms()
    {
        // Run 866a897b (issue #746): only the first letter of "Agent-Level" was lowered, and "RTW-A" must stay.
        var keywords = ArticleKeywords.From(null, null,
            new[] { "Architectural and Agent-Level Safety Mechanisms", "Defences such as RTW-A", "LLM Agents and GPT-4" });

        Assert.Equal(new[] { "architectural and agent-level safety mechanisms", "defences such as RTW-A", "LLM agents and GPT-4" }, keywords);
    }

    [Fact]
    public void ASearchStringIsKeptAsAKeywordOnlyWhenItHasAtMostThreeWords()
    {
        // The four strings of run 8942b961 (issue #681): whole sentences of search terms are not keywords.
        var keywords = ArticleKeywords.From("agentic AI software frameworks",
            new[] { "agentic AI software frameworks", "LLM agent development frameworks", "evaluating autonomous agent fault tolerance", "multi-agent orchestration" },
            new[] { "Plan reuse", "Latency", "Compliance" });

        Assert.Equal(new[] { "agentic AI software frameworks", "plan reuse", "latency", "compliance", "multi-agent orchestration" }, keywords);
        Assert.DoesNotContain("LLM agent development frameworks", keywords);
        Assert.DoesNotContain("evaluating autonomous agent fault tolerance", keywords);
    }

    [Fact]
    public void KeywordsSplitBooleanSearchStringsAndDropRepeats()
    {
        var keywords = ArticleKeywords.From("Context engineering for LLM agents",
            new[] { "TITLE-ABS-KEY(\"context engineering\" OR \"context window management\") AND agent*", "LLM agents; prompt caching" },
            new[] { "Context Window Management", "MCP servers" });

        // "context engineering", "agent" and "LLM agents" sit inside the topic, and the theme repeats a phrase of the search string.
        Assert.Equal(new[] { "context engineering for LLM agents", "context window management", "MCP servers", "prompt caching" }, keywords);
        Assert.DoesNotContain(keywords, k => k.Contains('"') || k.Contains('*') || k.Contains("OR") || k.Contains("TITLE"));
    }

    [Fact]
    public void KeywordsStopAtSevenAndSkipLongOrEmptyPhrases()
    {
        var themes = Enumerable.Range(1, 12).Select(i => $"theme number {i}");
        var keywords = ArticleKeywords.From("a phrase that is far too long to be a keyword", new[] { "the of and", "" }, themes);

        Assert.Equal(ArticleKeywords.Max, keywords.Count);
        Assert.Equal("theme number 1", keywords[0]);
        Assert.Empty(ArticleKeywords.From(null, null, null));
    }

    [Fact]
    public void TheRunningHeaderEscapesEveryCharacterThatCouldEndTheRule()
    {
        var info = new ArticleInfo { RunId = Guid.Parse("c5ff8a41-4f72-43c5-a5bd-631fef922e62"), Title = "Agents \"quoted\" }</style><script>x</script>: a review" };

        string css = info.RunningHeaderCss();

        Assert.DoesNotContain("<", css);
        Assert.DoesNotContain("}</", css);
        Assert.Contains("@page :first { @top-left { content: none; }", css);
        Assert.Contains(ArticleInfo.CssString("TraceableAI · run c5ff8a41"), css);
        Assert.Equal("\"Agents \\22  \\3C \"", ArticleInfo.CssString("Agents \" <"));
    }

    [Fact]
    public void TheShortTitleIsThePartBeforeTheColonOrCutAtAWord()
    {
        Assert.Equal("Safety Mechanisms in Agentic AI Frameworks", new ArticleInfo { Title = "Safety Mechanisms in Agentic AI Frameworks: A Systematic Literature Review" }.ShortTitle);
        Assert.Equal("Short: a title", new ArticleInfo { Title = "Short: a title" }.ShortTitle);
        string cut = new ArticleInfo { Title = string.Join(' ', Enumerable.Repeat("word", 30)) }.ShortTitle;
        Assert.True(cut.Length <= 61);
        Assert.EndsWith("word…", cut);
    }

    [Fact]
    public void TheSystematicFrontPageComesFromTheLedger()
    {
        var runId = Guid.NewGuid();
        var state = new ReviewState
        {
            SearchQuery = "agent loops",
            SearchPerspectives = { "agent loops", "agent safety" },
            Timestamp = new DateTime(2026, 11, 19, 19, 4, 1, DateTimeKind.Utc),
            CompletedUtc = new DateTime(2026, 11, 20, 1, 0, 0, DateTimeKind.Utc),
            SearchLogs = { new PlatformSearchLog { Timestamp = "2026-11-19 19:04:19 UTC" } },
            Stats = new ReviewStats { TotalIdentified = 6, Included = 4 },
            ProtocolSha256 = new string('a', 64),
            RunSettings = new RunSettingsRecord { Model = "large", FastModel = "small", AppVersion = "1.0.0+40b00a0c59f6b49e121c30d1d6d98ac8f3d3c961" },
            ThematicSynthesis = new ThematicCodebook { Themes = { new Theme { Name = "Defect reduction" } } },
        };

        var info = ArticleInfo.ForSystematic(runId, state, new PrismaReport(), "A title", "An abstract.", hasProtocol: true);

        // Six records found make a pilot search, so the kicker says so (issue #554); a full search keeps "Systematic review".
        Assert.Equal(("Pilot systematic search", "PRISMA 2020"), (info.Kind, info.Guideline));
        state.Stats.TotalIdentified = 400;
        Assert.Equal("Systematic review", ArticleInfo.ForSystematic(runId, state, new PrismaReport(), "A title", "An abstract.", hasProtocol: true).Kind);
        Assert.Equal((6, 4, "studies included"), (info.Found, info.Included, info.IncludedLabel));
        Assert.Equal(new[] { "large", "small" }, info.Models);
        Assert.Equal("19 November 2026", ArticleInfo.Date(info.SearchedUtc));
        Assert.Equal("20 November 2026", ArticleInfo.Date(info.CompletedUtc));
        Assert.Equal(new[] { "agent loops", "defect reduction", "agent safety" }, info.Keywords);
        Assert.Equal(new string('a', 64), info.ProtocolFingerprint);
        Assert.Equal("TraceableAI v1.0.0 (40b00a0)", info.ToolLine);
        Assert.Equal($"https://example.org/api/workspace/{runId}/archive", ArticleInfo.Absolute("https://example.org/", info.ArchivePath));
        Assert.Equal($"TraceableAI. (2026). A title [Pilot systematic search, run {runId.ToString("N")[..8]}; not peer reviewed]. Version 1.0.0. https://example.org/spec-matrix/{runId}",
            info.HowToCite("https://example.org/"));
        Assert.Null(info.VersionStrip);

        state.Method = LivingProfile.Key;
        state.Living = new LivingPlan();
        state.LivingUpdate = new LivingUpdateRecord { ParentVersion = "1", Version = "2", CarriedIncluded = 2 };
        state.Phases.Screening.AddRange(new[] { "a", "b" }.Select(id => new ScreeningLog(id, id, "Included", "", "", "", Origin: PrismaReviewEngine.OriginEarlierVersion)));
        var living = ArticleInfo.ForSystematic(runId, state, new PrismaReport(), "A title", "An abstract.", hasProtocol: true);
        Assert.Equal(("A title: a living systematic review (version 2)", "Living systematic review", "PRISMA 2020 and PRISMA-LSR"), (living.Title, living.Series, living.Guideline));
        Assert.StartsWith("Version 2 | searched", living.VersionStrip);
        Assert.Equal((6, "studies included"), (living.Included, living.IncludedLabel));
    }

    [Fact]
    public void TheMultivocalFrontPageComesFromTheRunsFiles()
    {
        var input = MultivocalPaperTests.Input();
        var paper = new MultivocalPaperFile { Title = "Context: a review", Abstract = "Text.", Model = "large", CheckedUtc = new DateTime(2026, 10, 7), AppVersion = "0.4.1" };

        var info = MultivocalArticleInfo.For(input, paper, hasProtocol: false);

        Assert.Equal(("Grey literature review", "Garousi et al. (2019)"), (info.Kind, info.Guideline));
        Assert.Equal(5, info.Found);
        Assert.Equal(MultivocalPaperParts.Flow(input).Extracted, info.Included);
        Assert.Equal("abc123", info.ProtocolFingerprint);
        Assert.Contains("short contexts", info.Keywords);
        Assert.Equal($"mlr-paper/{input.Planned.RunId}", info.ReportPath);
        Assert.False(info.HasProtocol);
        Assert.DoesNotContain("doi", info.HowToCite("https://example.org/"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AGalleryCopyNamesItsOwnAddressAndLinksNowhereIntoTheRun()
    {
        var runId = Guid.NewGuid();
        var own = ArticleInfo.ForSystematic(runId, null, new PrismaReport(), "T", "A.", hasProtocol: false);
        var copy = ArticleInfo.ForSystematic(runId, null, new PrismaReport(), "T", "A.", hasProtocol: false, galleryPath: "/gallery/abc/v/2");
        Assert.True(own.LinksToRun);
        Assert.Equal($"spec-matrix/{runId}", own.ReportPath);
        Assert.False(copy.LinksToRun);
        Assert.Equal("gallery/abc/v/2", copy.ReportPath);
    }
}
