using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Records removed before screening must be listed in the ledger with their reason, and duplicates must be
/// caught across sources (the same paper from arXiv and OpenAlex counts once).
/// </summary>
public class RemovedRecordsTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "removed-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        TestFolders.TryDelete(_root);
    }

    private class ListSource : IAcademicSource
    {
        private readonly List<AcademicPaper> _papers;
        public ListSource(string name, List<AcademicPaper> papers) { SourceName = name; _papers = papers; }
        public string SourceName { get; }
        public Task<List<AcademicPaper>> FetchPapersAsync(string query, int maxResults = 5) => Task.FromResult(_papers.ToList());
    }

    private static AcademicPaper Paper(string id, string title, int year, string? doi = null, string abstractText = "An abstract about agents.", string? language = null) =>
        new(id, title, abstractText, $"Published: {year}", new() { "Jane Doe" }, "Future Internet", doi, Language: language);

    private PrismaReviewEngine Engine(IAcademicSource arxiv, IAcademicSource openAlex, ReviewModulesOptions? modules = null) =>
        new("test-key", "", null, null, null, new RunsOptions())
        {
            WorkspaceRoot = _root,
            Modules = modules ?? new(),
            ChatFactory = _ => new FakeChatService().RespondsWith(prompt =>
                prompt.Contains("Propose exactly 3 additional") ? """{"perspectives":[]}"""
                : prompt.Contains("Evaluate the following academic paper") ? """{"decision":"Included","reasoning":"ok","briefSummary":"s"}"""
                : "{}"),
            SourceFactory = key => key == "arxiv" ? arxiv : openAlex,
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        };

    [Theory]
    [InlineData("rapid", 2, 1)]
    [InlineData("systematic", 0, 0)]
    public async Task ARapidRunRemovesRecordsInAnotherLanguageAndCountsThoseWithNone(string method, int otherLanguage, int unknown)
    {
        var arxiv = new ListSource("arXiv API", new()
        {
            Paper("http://arxiv.org/abs/1", "Agent loops for safety", 2025, language: "en"),
            Paper("http://arxiv.org/abs/2", "Agenten im Netz", 2025, language: "de"),
            Paper("http://arxiv.org/abs/3", "Agent memory", 2025),
        });
        var openAlex = new ListSource("OpenAlex", new()
        {
            Paper("OPENALEX_Wa", "Agents dans la grille", 2024, "10.1000/fr", language: "fr"),
            Paper("OPENALEX_Wb", "Agent planning", 2024, language: "eng"),
        });
        var runId = Guid.NewGuid();

        await Engine(arxiv, openAlex, new() { Preview = { "rapid" } }).RunReviewAsync(runId, new ReviewRequest("agents", "o", "i", "e", 5,
            SelectedSources: new[] { "arxiv", "openalex" }, YearFrom: 2020, YearTo: 2026, Method: method, YearReason: "Agents took off after 2020."));

        var state = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions()) { WorkspaceRoot = _root }.LoadState(runId)!;
        Assert.Equal(otherLanguage, state.Stats.OtherLanguage);
        Assert.Equal(unknown, state.Stats.LanguageUnknown);
        Assert.Equal(otherLanguage == 0 ? Array.Empty<string>() : new[] { "OPENALEX_Wa", "http://arxiv.org/abs/2" },
            state.RemovedBeforeScreening.Where(r => r.Reason == RemovedRecord.OtherLanguage).Select(r => r.PaperId).OrderBy(id => id, StringComparer.Ordinal));
        Assert.Equal(5 - otherLanguage, state.Stats.TotalIdentified - state.RemovedBeforeScreening.Count);
        var flow = PrismaFlowCounts.From(state);
        Assert.True(flow.IsConsistent);
        Assert.Equal(otherLanguage > 0, PrismaFlowDiagram.ToTikz(flow).Contains($"Not in English (n = {otherLanguage})"));
        var rows = SourceCounts.From(state);
        Assert.Equal(otherLanguage == 0 ? new[] { 0, 0 } : new[] { 1, 1 }, rows.Select(r => r.OtherLanguage));
        Assert.Equal(otherLanguage > 0, SourceCounts.Latex(rows, "tab:counts", t => t).Contains("Not in English"));
    }

    [Fact]
    public async Task RemovedRecordsAreListedWithTheirReasonAndMatchTheCounters()
    {
        var arxiv = new ListSource("arXiv API", new()
        {
            Paper("http://arxiv.org/abs/1", "Agent loops for safety", 2025, "10.1000/abc", "Document Classification: Article"),
            Paper("http://arxiv.org/abs/2", "Agent governance", 2024),
            Paper("http://arxiv.org/abs/3", "An old agent paper", 2012),
        });
        var openAlex = new ListSource("OpenAlex", new()
        {
            Paper("OPENALEX_Wx", "Agent Loops for Safety.", 2025, abstractText: ""), // same title, no abstract: not a better copy
            Paper("OPENALEX_Wy", "Completely different title", 2012, "https://doi.org/10.1000/ABC", "The real abstract of the loops paper."), // same DOI, outside the years: not a better copy, but its abstract fills
            Paper("OPENALEX_Wz", "Agent memory", 2025),
            Paper("OPENALEX_Ww", "Agent planning", 2025),
            Paper("OPENALEX_Wv", "Agent tools", 2025),                         // third candidate: over the cap of 2
        });

        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions())
        {
            WorkspaceRoot = _root,
            ChatFactory = _ => new FakeChatService().RespondsWith(prompt =>
                prompt.Contains("Propose exactly 3 additional") ? """{"perspectives":[]}"""
                : prompt.Contains("Evaluate the following academic paper") ? """{"decision":"Included","reasoning":"ok","briefSummary":"s"}"""
                : "{}"),
            SourceFactory = key => key == "arxiv" ? arxiv : openAlex,
            // No full-text download: the records are fakes, and the tests make no network calls (NoNetwork).
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        };
        var runId = Guid.NewGuid();

        await engine.RunReviewAsync(runId, new ReviewRequest("agents", "o", "i", "e", 2,
            SelectedSources: new[] { "arxiv", "openalex" }, YearFrom: 2020, YearTo: 2026));

        var state = engine.LoadState(runId)!;
        var removed = state.RemovedBeforeScreening;

        Assert.Equal(2, state.Stats.DuplicatesRemoved);
        Assert.Equal(1, state.Stats.OutsideDateRange);
        Assert.Equal(1, state.Stats.CappedBeyondMaxResults);
        Assert.Equal(state.Stats.DuplicatesRemoved + state.Stats.OutsideDateRange + state.Stats.CappedBeyondMaxResults, removed.Count);
        Assert.True(PrismaFlowCounts.From(state).IsConsistent);

        var byTitle = removed.Single(r => r.PaperId == "OPENALEX_Wx");
        Assert.Equal(RemovedRecord.Duplicate, byTitle.Reason);
        Assert.Equal("http://arxiv.org/abs/1", byTitle.DuplicateOf);

        var byDoi = removed.Single(r => r.PaperId == "OPENALEX_Wy");
        Assert.Equal("http://arxiv.org/abs/1", byDoi.DuplicateOf);
        Assert.Equal("10.1000/abc", byDoi.Doi);

        var old = removed.Single(r => r.Reason == RemovedRecord.OutsideYearRange);
        Assert.Equal(2012, old.Year);
        Assert.Equal("arXiv API", old.Source);

        Assert.Equal("OPENALEX_Wv", removed.Single(r => r.Reason == RemovedRecord.OverCap).PaperId);

        var fill = Assert.Single(state.AbstractFills!);
        Assert.Equal(("http://arxiv.org/abs/1", "10.1000/abc", "OpenAlex"), (fill.PaperId, fill.Doi, fill.AbstractFrom));
        Assert.Equal("The real abstract of the loops paper.", state.Phases.Screening.Single(l => l.PaperId == "http://arxiv.org/abs/1").Abstract);
    }

    [Fact]
    public void ARecordWithNoCopyThatHasAnAbstractIsScreenedWithAnEmptyOne()
    {
        var copies = new AbstractCopies();
        copies.Remember(Paper("A", "Other", 2025, "10.1000/other", "No abstract metadata available."), "OpenAlex");
        var ledger = new List<AbstractFillRecord>();

        var filled = copies.Fill(new() { (Paper("S", "Scopus only", 2025, "10.1000/other", "Document Classification: Article"), "ScienceDirect API"), (Paper("T", "No DOI", 2025, null, ""), "ScienceDirect API") }, ledger);

        Assert.All(filled, f => Assert.Equal("", f.Paper.Abstract));
        Assert.Empty(ledger);
    }

    private sealed class AbstractIndex : ICitationGraph
    {
        public string SourceName => "OpenAlex";
        public List<string> Asked { get; } = new();
        public Task<CitationNeighbours> GetCitationNeighboursAsync(string doi, int perDirection) => throw new NotSupportedException();
        public Task<string?> GetAbstractAsync(string doi)
        {
            lock (Asked) Asked.Add(doi);
            return doi == "10.1000/down" ? throw new HttpRequestException("down") : Task.FromResult(doi == "10.1000/known" ? "Electric tractors cut running costs on family farms." : null);
        }
    }

    [Fact]
    public async Task ARecordStillWithoutAnAbstractIsLookedUpByItsDoiAndTheLedgerNamesTheIndex()
    {
        // Issue #1300: every Scopus record of the 8 December benchmark runs was screened from its title alone.
        var index = new AbstractIndex();
        var ledger = new List<AbstractFillRecord>();
        var candidates = new List<(AcademicPaper Paper, string SourceName)>
        {
            (Paper("S1", "Electric tractor system for family farming", 2025, "10.1000/known", ""), "ScienceDirect API"),
            (Paper("S2", "Not in the index", 2025, "10.1000/unknown", ""), "ScienceDirect API"),
            (Paper("S3", "Index down", 2025, "10.1000/down", ""), "ScienceDirect API"),
            (Paper("S4", "No DOI", 2025, null, ""), "ScienceDirect API"),
            (Paper("A1", "Has one", 2025, "10.1000/has"), "arXiv API"),
        };

        var filled = await AbstractLookup.FillAsync(candidates, index, ledger);

        Assert.Equal("Electric tractors cut running costs on family farms.", filled[0].Paper.Abstract);
        Assert.Equal(new[] { "", "", "" }, filled.Skip(1).Take(3).Select(f => f.Paper.Abstract));
        Assert.Equal("An abstract about agents.", filled[4].Paper.Abstract);
        Assert.Equal(candidates.Select(c => c.Paper.Id), filled.Select(f => f.Paper.Id));
        var fill = Assert.Single(ledger);
        Assert.Equal(("S1", "10.1000/known", "OpenAlex (looked up by DOI)"), (fill.PaperId, fill.Doi, fill.AbstractFrom));
        Assert.DoesNotContain("10.1000/has", index.Asked);
    }

    [Theory]
    [InlineData(2026, "Document Classification: Article", 2025, "A real abstract.", "OA1", "Outside year range", null)]
    [InlineData(2025, "", 2025, "A real abstract.", "OA1", "Duplicate", "OA1")]
    [InlineData(2025, "Document Classification: Article", 2025, "A real abstract.", "OA1", "Duplicate", "OA1")]
    [InlineData(2025, "No abstract metadata available.", 2025, "A real abstract.", "OA1", "Duplicate", "OA1")]
    [InlineData(2025, "A real abstract.", 2024, "Another real abstract.", "OA1", "Duplicate", "OA1")]
    [InlineData(2024, "A real abstract.", 2025, "Another real abstract.", "SC1", "Duplicate", "SC1")]
    public async Task TheCopyWithARealAbstractAndTheEarliestYearIsKeptAndANoteOfTheOthersIsOnFile(
        int scopusYear, string scopusAbstract, int openAlexYear, string openAlexAbstract, string keptId, string scopusOrOtherReason, string? pointsTo)
    {
        const string title = "Fault diagnosis with language model agents";
        var scopus = new ListSource("Scopus / ScienceDirect", new() { new("SC1", title, scopusAbstract, $"Published: {scopusYear}", new() { "Jane Doe" }, "IJPR") });
        var openAlex = new ListSource("OpenAlex", new() { new("OA1", title, openAlexAbstract, $"Published: {openAlexYear}", new() { "Jane Doe" }, "IJPR") });
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions())
        {
            WorkspaceRoot = _root,
            ChatFactory = _ => new FakeChatService().RespondsWith(prompt =>
                prompt.Contains("Evaluate the following academic paper") ? """{"decision":"Included","reasoning":"ok","briefSummary":"s"}""" : "{}"),
            SourceFactory = key => key == "arxiv" ? scopus : openAlex,
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        };
        var runId = Guid.NewGuid();

        await engine.RunReviewAsync(runId, new ReviewRequest("agents", "o", "i", "e", 5, SelectedSources: new[] { "arxiv", "openalex" },
            DualScreening: false, YearFrom: 2020, YearTo: 2025, SearchStrings: Array.Empty<string>()));

        var state = engine.LoadState(runId)!;
        Assert.Equal(keptId, Assert.Single(state.Phases.Screening).PaperId);
        var lost = Assert.Single(state.RemovedBeforeScreening);
        Assert.Equal(keptId == "OA1" ? "SC1" : "OA1", lost.PaperId);
        Assert.Equal(scopusOrOtherReason, lost.Reason);
        Assert.Equal(pointsTo, lost.DuplicateOf);
        Assert.True(PrismaFlowCounts.From(state).IsConsistent);
    }

    [Fact]
    public async Task APreprintAndItsPublishedVersionWithAnotherWordAreOneStudyAndThePublishedOneIsKept()
    {
        var arxiv = new ListSource("arXiv API", new() { new("http://arxiv.org/abs/2509.23113v1", "Exploring LLM-based frameworks for fault diagnosis",
            "A preprint abstract.", "Published: 2025", new() { "Ahmed Farahat", "Linxia Vidyaratne", "Chetan Gupta" }, "arXiv") });
        var openAlex = new ListSource("OpenAlex", new() { new("OPENALEX_W9", "Exploring LLM-based agentic frameworks for fault diagnosis",
            "A published abstract.", "Published: 2025", new() { "Hyunjoon Lee", "Linxia Vidyaratne", "Ahmed Farahat", "Chetan Gupta" }, "Annual Conference of the PHM Society") });
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions())
        {
            WorkspaceRoot = _root,
            ChatFactory = _ => new FakeChatService().RespondsWith(prompt =>
                prompt.Contains("Evaluate the following academic paper") ? """{"decision":"Included","reasoning":"ok","briefSummary":"s"}""" : "{}"),
            SourceFactory = key => key == "arxiv" ? arxiv : openAlex,
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        };
        var runId = Guid.NewGuid();

        await engine.RunReviewAsync(runId, new ReviewRequest("fault diagnosis", "o", "i", "e", 5, SelectedSources: new[] { "arxiv", "openalex" },
            DualScreening: false, YearFrom: 2020, YearTo: 2026, SearchStrings: Array.Empty<string>()));

        var state = engine.LoadState(runId)!;
        Assert.Equal("OPENALEX_W9", Assert.Single(state.Phases.Screening).PaperId);
        var merged = Assert.Single(state.RemovedBeforeScreening);
        Assert.Equal(("http://arxiv.org/abs/2509.23113v1", RemovedRecord.Duplicate, "OPENALEX_W9"), (merged.PaperId, merged.Reason, merged.DuplicateOf));
        Assert.True(PrismaFlowCounts.From(state).IsConsistent);
    }

    [Theory]
    [InlineData("https://doi.org/10.1000/ABC", "10.1000/abc")]
    [InlineData("doi:10.48550/arXiv.2607.02703", "10.48550/arxiv.2607.02703")]
    [InlineData("XXX", null)]
    [InlineData(null, null)]
    public void DoisAreNormalisedForDuplicateDetection(string? input, string? expected)
    {
        Assert.Equal(expected, Doi.Normalize(input));
    }

    [Fact]
    public void TitlesIgnoreCaseAndPunctuation()
    {
        Assert.Equal(PaperTitle.Normalize("Agent Loops for Safety."), PaperTitle.Normalize("agent loops  for safety"));
    }
}
