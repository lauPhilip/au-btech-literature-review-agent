using AuBtechReviewAgent;
using System.Text.Json;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// The search for earlier reviews before screening (issue #1025): what the index is asked, which records the screener
// sees, what code keeps, and that every record is on file in prior-reviews.json with the raw answer's SHA-256.
public class PriorReviewSearchTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "prior-reviews-" + Guid.NewGuid().ToString("N"));

    public PriorReviewSearchTests() => Directory.CreateDirectory(_folder);
    public void Dispose() { try { Directory.Delete(_folder, true); } catch (IOException) { } }

    private static AcademicPaper Paper(string id, string title, string abstractText, int year = 2024) =>
        new(id, title, abstractText, $"Published: {year}", new() { "Jane Doe" }, "Computers and Electronics in Agriculture", "https://doi.org/10.1000/" + id);

    private sealed class ReviewIndex(PriorReviewHits? hits) : ICitationGraph
    {
        public string SourceName => "OpenAlex";
        public List<(string Query, int Limit, int ToYear)> Asked { get; } = new();
        public Task<CitationNeighbours> GetCitationNeighboursAsync(string doi, int perDirection) => throw new NotSupportedException();
        public Task<PriorReviewHits?> FindReviewsAsync(string query, int limit, int toYear)
        {
            Asked.Add((query, limit, toYear));
            return Task.FromResult(hits);
        }
    }

    [Fact]
    public async Task OnlyReviewsOfTheSameSubjectAreKeptAndEveryRecordIsOnFile()
    {
        var index = new ReviewIndex(new PriorReviewHits(new()
        {
            Paper("r1", "Electric tractors: a systematic review", "We review 40 studies of battery-electric tractors on farms.", 2023),
            Paper("r2", "Deep learning in crop disease detection: a survey", "A survey of convolutional networks for leaf images."),
            Paper("r3", "Farm electrification", ""),
        }, "{\"results\":[]}"));
        var chat = new FakeChatService().RespondsWith(prompt => prompt.Contains("battery-electric")
            ? "{\"recordSubject\":\"electric tractors in farming\",\"onSubject\":\"yes\"}"
            : "{\"recordSubject\":\"crop disease detection\",\"onSubject\":\"no\"}");

        var file = await PriorReviewSearch.RunAsync(chat, index, "electric tractors", new[] { "What limits the use of electric tractors?" }, 2025, _folder);

        Assert.Equal(("electric tractors", PriorReviewSearch.Limit, 2025), Assert.Single(index.Asked));
        Assert.Equal(2, chat.Prompts.Count);
        Assert.All(chat.Prompts, p => Assert.Contains(PromptSafety.OpenTag, p));
        var kept = Assert.Single(file!.Kept);
        Assert.Equal(("Electric tractors: a systematic review", 2023, "10.1000/r1"), (kept.Title, kept.Year, kept.Doi));
        Assert.Equal(new[] { "kept: a review of the same subject", "left out: the screener's subject answer was \"no\"", "not screened: the record has no abstract to quote" },
            file.Records.Select(r => r.Reason));
        var saved = JsonSerializer.Deserialize<PriorReviewFile>(File.ReadAllText(Path.Combine(_folder, PriorReviewFile.FileName)))!;
        Assert.Equal(3, saved.Records.Count);
        Assert.Equal(RunManifest.Sha256(File.ReadAllBytes(Path.Combine(_folder, RunArchive.RawResponsesFolder, PriorReviewSearch.RawFile))), saved.RawResponseSha256);
    }

    [Fact]
    public async Task AnIndexWithoutASearchForReviewsWritesNothingAndAFailedSearchIsOnFile()
    {
        Assert.Null(await PriorReviewSearch.RunAsync(new FakeChatService(), new ReviewIndex(null), "electric tractors", null, 2025, _folder));
        Assert.False(File.Exists(Path.Combine(_folder, PriorReviewFile.FileName)));

        var failing = new FakeChatService();
        var file = await PriorReviewSearch.RunAsync(failing, new ThrowingIndex(), "electric tractors", null, 2025, _folder);
        Assert.StartsWith("The search failed", file!.Error);
        Assert.Empty(file.Records);
        Assert.Empty(failing.Prompts);
    }

    private sealed class ThrowingIndex : ICitationGraph
    {
        public string SourceName => "OpenAlex";
        public Task<CitationNeighbours> GetCitationNeighboursAsync(string doi, int perDirection) => throw new NotSupportedException();
        public Task<PriorReviewHits?> FindReviewsAsync(string query, int limit, int toYear) => throw new HttpRequestException("down");
    }

    [Theory]
    [InlineData(2025, "&filter=type:review,publication_year:<2026&per-page=15")]
    [InlineData(0, "&filter=type:review&per-page=15")]
    public void OpenAlexIsAskedForReviewsUpToTheRunsLastYear(int toYear, string expected) =>
        Assert.EndsWith(expected, OpenAlexSource.ReviewsUrl("electric tractors", PriorReviewSearch.Limit, toYear));
}
