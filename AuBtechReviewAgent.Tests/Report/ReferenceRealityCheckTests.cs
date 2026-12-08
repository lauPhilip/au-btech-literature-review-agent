using System.Net;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// The reference reality check against fake Crossref, OpenAlex and arXiv answers: a reference that matches its record is
// confirmed, one whose DOI names another work or another first author or year is a mismatch and is left as it was, one
// no registry knows is not found, and one whose service failed is not checked. No test touches the network.
public class ReferenceRealityCheckTests : IDisposable
{
    private readonly string _run = Path.Join(Path.GetTempPath(), "reality-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _asked = new();

    public void Dispose() => TestFolders.TryDelete(_run);

    internal static string CrossrefWork(string doi, string title, string family, int year) =>
        $$$$"""{"status":"ok","message":{"DOI":"{{{{doi}}}}","type":"journal-article","title":["{{{{title}}}}"],"author":[{"given":"Ann","family":"{{{{family}}}}"}],"container-title":["Journal of Tests"],"published-online":{"date-parts":[[{{{{year - 1}}}},11,2]]},"issued":{"date-parts":[[{{{{year}}}}]]}}}""";

    internal static string OpenAlexWork(string title, string author, int year) =>
        $$$$"""{"id":"https://openalex.org/W1","title":"{{{{title}}}}","publication_year":{{{{year}}}},"authorships":[{"author":{"display_name":"{{{{author}}}}"}}]}""";

    private Func<string, Task<string>> Answers(Dictionary<string, string> byUrl, bool failRest = false) => url =>
    {
        _asked.Add(url);
        foreach (var (key, body) in byUrl) if (url.Contains(key, StringComparison.Ordinal)) return Task.FromResult(body);
        if (failRest) throw new HttpRequestException("service unavailable", null, HttpStatusCode.ServiceUnavailable);
        throw new HttpRequestException("not found", null, HttpStatusCode.NotFound);
    };

    internal static ScreeningLog Log(string id, string title, string? doi, string author, int year) =>
        new(id, title, "Included", "fits", "REF", "", Year: year, Authors: new() { author }, Doi: doi);

    private Task<ReferenceRealityFile> Check(Func<string, Task<string>> get, params ScreeningLog[] logs) =>
        ReferenceRealityCheck.CheckAsync(logs, _run, get, u => u, u => u);

    [Fact]
    public async Task AReferenceThatMatchesItsCrossrefRecordIsConfirmed()
    {
        var get = Answers(new() { ["works/10.1234/a"] = CrossrefWork("10.1234/a", "Agent loops for safe orchestration", "Müller", 2024) });

        var file = await Check(get, Log("A", "Agent loops for safe orchestration", "https://doi.org/10.1234/a", "Muller, A.", 2023));

        var entry = Assert.Single(file.References);
        Assert.Equal(RealityStatus.Confirmed, entry.Status);
        Assert.Equal(ReferenceAnswers.Crossref, entry.Service);
        Assert.Equal(new[] { "title", "first author", "year" }, entry.Compared);
        Assert.Equal("DOI", entry.By);
    }

    [Fact]
    public async Task ADoiThatNamesAnotherWorkIsAMismatchWithEachDifferingField()
    {
        var get = Answers(new() { ["works/10.1234/b"] = CrossrefWork("10.1234/b", "Soil nitrogen in winter wheat", "Lee", 2019) });

        var entry = Assert.Single((await Check(get, Log("B", "Agent loops for safe orchestration", "10.1234/b", "Smith, J.", 2023))).References);

        Assert.Equal(RealityStatus.Mismatch, entry.Status);
        Assert.Equal(new[] { "title", "first author", "year" }, entry.Differences.Select(d => d.Field));
        Assert.Equal("Lee", entry.Differences[1].Registry);
        Assert.Equal("Smith", entry.Differences[1].Reference);
        Assert.Equal("2018 or 2019", entry.Differences[2].Registry);
    }

    [Fact]
    public async Task ADoiCrossrefDoesNotKnowIsResolvedAtOpenAlex()
    {
        var get = Answers(new() { ["openalex.org/works/doi:10.5281/zenodo.1"] = OpenAlexWork("A dataset of agent traces", "Ann Lee", 2022) });

        var entry = Assert.Single((await Check(get, Log("C", "A dataset of agent traces", "10.5281/zenodo.1", "Lee, A.", 2022))).References);

        Assert.Equal(RealityStatus.Confirmed, entry.Status);
        Assert.Equal(ReferenceAnswers.OpenAlex, entry.Service);
        Assert.Equal(new[] { "not found", "fetched" }, entry.Lookups.Select(l => l.Status));
    }

    // Issue #1141: arXiv's year is the preprint's, so an earlier one is no fault for a paper cited from its conference.
    [Theory]
    [InlineData("arXiv", 2023, 2024, "International Conference on Learning Representations", false)]
    [InlineData("arXiv", 2023, 2024, "arXiv", true)]
    [InlineData("arXiv", 2023, 2024, "", true)]
    [InlineData("arXiv", 2025, 2024, "International Conference on Machine Learning", true)]
    [InlineData("Crossref", 2023, 2024, "Journal of Tests", true)]
    public void AYearIsADifferenceUnlessItIsTheEarlierPreprintsYear(string service, int registryYear, int citedYear, string venue, bool differs)
    {
        var entry = new ReferenceRealityEntry();
        var log = Log("Y", "Agent loops", null, "Lee, A.", citedYear) with { VenueName = venue };

        ReferenceRealityCheck.Compare(entry, log, new RegistryRecord(service, "Agent loops", "Lee, Ann", new[] { registryYear }));

        Assert.Equal(differs, entry.Differences.Any(d => d.Field == "year"));
        Assert.Contains("year", entry.Compared);
    }

    [Fact]
    public async Task AReferenceWithoutADoiIsFoundByACloseTitleOrNotFound()
    {
        var search = """{"message":{"items":[{"DOI":"10.9/x","type":"journal-article","title":["Something else entirely"],"author":[{"family":"Roe"}]},{"DOI":"10.9/y","type":"journal-article","title":["Agent memory in early orchestration systems"],"author":[{"given":"B","family":"Field"}],"issued":{"date-parts":[[2021]]}}]}}""";
        var get = Answers(new() { ["query.bibliographic=Agent%20memory"] = search, ["search=Made%20up"] = """{"results":[]}""" });

        var file = await Check(get,
            Log("D", "Agent memory in early orchestration systems", null, "Field, B.", 2021),
            Log("E", "Made up title of a paper nobody wrote", null, "Nobody, N.", 2020));

        Assert.Equal(RealityStatus.Confirmed, file.References[0].Status);
        Assert.Equal("title", file.References[0].By);
        Assert.Equal(RealityStatus.NotFound, file.References[1].Status);
        Assert.Contains("with a close title", file.References[1].Reason);
        Assert.Equal(2, file.References[1].Lookups.Count);
    }

    [Fact]
    public async Task AServiceThatFailsLeavesTheReferenceNotCheckedAndUnchanged()
    {
        var log = Log("F", "Agent loops for safe orchestration", "10.1234/f", "Smith, J.", 2023);

        var entry = Assert.Single((await Check(Answers(new(), failRest: true), log)).References);

        Assert.Equal(RealityStatus.NotChecked, entry.Status);
        Assert.Contains("did not answer", entry.Reason);
        Assert.Equal("10.1234/f", log.Doi);
    }

    [Fact]
    public async Task AnArxivPreprintIsResolvedAtArxivAndASavedAnswerIsReused()
    {
        const string atom = """<feed xmlns="http://www.w3.org/2005/Atom"><entry><id>http://arxiv.org/abs/2401.00001v1</id><published>2024-01-02T00:00:00Z</published><title>Agent loops</title><author><name>Ann Lee</name></author></entry></feed>""";
        var get = Answers(new() { ["export.arxiv.org/api/query?id_list=2401.00001"] = atom });
        var log = Log("ARXIV_1", "Agent loops", "10.48550/arXiv.2401.00001", "Lee, A.", 2024);

        var first = Assert.Single((await Check(get, log)).References);
        var second = Assert.Single((await Check(get, log)).References);

        Assert.Equal(RealityStatus.Confirmed, first.Status);
        Assert.Equal(ReferenceAnswers.Arxiv, first.Service);
        Assert.Equal("saved answer reused", second.Lookups[0].Status);
        Assert.Single(_asked);
    }

    [Theory]
    [InlineData("Smith, J.", "Smith, John", true)]
    [InlineData("J. Smith", "Smith, John", true)]
    [InlineData("de la Fuente, J. C.", "Juan Carlos de la Fuente", true)]
    [InlineData("Smith, J.", "Lee, Ann", false)]
    // Issue #1126: a family name of one or two initials matches itself, and not another.
    [InlineData("V, Nagendra Kumar V", "V, Nagendra Kumar", true)]
    [InlineData("C M, Harshith", "C M, Harshith", true)]
    [InlineData("K R, Kavyashree", "C M, Harshith", false)]
    public void FirstAuthorsAreComparedByFamilyName(string reference, string registry, bool same) =>
        Assert.Equal(same, ReferenceRealityCheck.SameFirstAuthor(reference, registry));

    [Fact]
    public void TitlesDifferingOnlyInSmallWordsStillMatch()
    {
        Assert.True(ReferenceRealityCheck.TitlesMatch("Large language models for systematic reviews: a scoping review", "Large Language Models for Systematic Reviews — A Scoping Review"));
        Assert.False(ReferenceRealityCheck.TitlesMatch("Large language models for systematic reviews", "Soil nitrogen in winter wheat"));
    }

    private static ReferenceRealityEntry Entry(string id, string status, params ReferenceFieldDifference[] differences) => new()
    {
        PaperId = id, Status = status, Service = ReferenceAnswers.Crossref, Differences = differences.ToList(),
        Lookups = new() { new ReferenceLookupLog { Service = ReferenceAnswers.Crossref } },
    };

    [Theory]
    [InlineData(new[] { "confirmed" }, "the one reference was checked in code against Crossref", "Of them, it was confirmed.")]
    [InlineData(new[] { "confirmed", "confirmed", "mismatch" }, "each of the 3 references was checked", "Of them, 2 were confirmed and 1 differed from its record and is marked under its title in Table A.1, without being changed.")]
    [InlineData(new[] { "confirmed", "not found", "not checked" }, "each of the 3 references", "1 was confirmed, 1 was not found and is marked the same way and 1 could not be checked because the service did not answer.")]
    public void TheMethodsSentenceCountsEachVerdict(string[] statuses, string opening, string outcome)
    {
        var file = new ReferenceRealityFile { References = statuses.Select((s, i) => Entry($"P{i}", s)).ToList() };

        string sentence = ReferenceRealityText.Sentence(file);

        Assert.Contains(opening, sentence);
        Assert.Contains(outcome, sentence);
        Assert.EndsWith("every lookup and verdict is listed in reference-reality.json.", sentence);
        Assert.Equal("", ReferenceRealityText.Sentence(null));
    }

    [Fact]
    public void AMismatchOrAMissingRecordIsNotedForTheReaderAndAConfirmedOneIsNot()
    {
        var file = new ReferenceRealityFile
        {
            References =
            {
                Entry("M", RealityStatus.Mismatch, new ReferenceFieldDifference { Field = "first author", Reference = "Smith", Registry = "Lee" },
                    new ReferenceFieldDifference { Field = "year", Reference = "2023", Registry = "2019" }),
                Entry("N", RealityStatus.NotFound),
                Entry("C", RealityStatus.Confirmed),
            },
        };

        Assert.Equal("Reference differs from Crossref's record: the first author there is Lee; the year there is 2019.", ReferenceRealityText.Note(file, "M"));
        Assert.Equal("Reference not confirmed: no record of this work was found at Crossref.", ReferenceRealityText.Note(file, "N"));
        Assert.Null(ReferenceRealityText.Note(file, "C"));
        Assert.True(ReferenceRealityText.Serious(file.References[0]));
    }

    // Issue #1140: an author named twice is a fault the reader is told about, whatever the registry's first author is.
    [Fact]
    public void AnAuthorNamedTwiceIsAFault()
    {
        var entry = new ReferenceRealityEntry { PaperId = "R", Service = ReferenceAnswers.Arxiv };
        var log = Log("R", "Agent loops", null, "Farahat, A.", 2025) with { Authors = new() { "Ahmed Farahat", "Linxia Vidyaratne", "Ahmed Farahat" } };

        ReferenceRealityCheck.Compare(entry, log, new RegistryRecord(ReferenceAnswers.Arxiv, "Agent loops", "Farahat, Ahmed", new[] { 2025 }));

        Assert.Equal(RealityStatus.Mismatch, entry.Status);
        Assert.Equal("Reference differs from arXiv's record: the reference names Farahat, A. twice.",
            ReferenceRealityText.Note(new ReferenceRealityFile { References = { entry } }, "R"));
        Assert.True(ReferenceRealityText.Serious(entry));
    }
}
