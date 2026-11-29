using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The second citation check and the way a check is cached or fails (issue #783, docs/mutation-testing.md): which
/// results go to the second check, how many excerpts it gets, what an upgraded result carries, that only an answer
/// that parses is cached, and what is written when the model call throws.
/// </summary>
public class SupportCheckSecondCheckTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "second-" + Guid.NewGuid().ToString("N"));
    public void Dispose() => TestFolders.TryDelete(_root);

    private const string Abstract = "Agent loops recover from faults through supervisor checks in production.";
    private const string Quote = "Agent loops recover from faults through supervisor checks";
    private const string Invented = "an invented quote that is not in the abstract";

    private static ReferencedPaper Paper(int n, params string[] chunks) =>
        new(n, $"P{n}", $"Paper {n}", Abstract, chunks.Select((c, i) => new DocumentChunk($"P{n}", i + 1, c)).ToList());

    private static CitedSentence Cited(int n) =>
        new("synthesis", n, $"Agent loops recover from faults [{n}].", new[] { n });

    private static string Answer(string verdict, string quote, string reason) =>
        $$"""{"results":[{"sentence":1,"verdict":"{{verdict}}","excerpt":"E1","quote":"{{quote}}","reason":"{{reason}}"}]}""";

    private static bool IsSecond(string prompt) => prompt.Contains("independent second reviewer");

    [Fact]
    public async Task OnlyPartlySupportedNotSupportedAndMisquotedResultsGoToTheSecondCheck()
    {
        var chat = new FakeChatService().RespondsWith(p => (IsSecond(p), p) switch
        {
            (false, _) when p.Contains("CITED PAPER [1]") => Answer("supported", Quote, "ok1"),
            (false, _) when p.Contains("CITED PAPER [2]") => Answer("partially_supported", Quote, "part2"),
            (false, _) when p.Contains("CITED PAPER [3]") => Answer("not_supported", "", "no3"),
            (false, _) when p.Contains("CITED PAPER [4]") => Answer("supported", Invented, "inv4"),
            (false, _) when p.Contains("CITED PAPER [5]") => """{"results":[]}""",
            (false, _) => Answer("not_in_excerpts", "", "absent6"),
            (true, _) when p.Contains("CITED PAPER [2]") => Answer("supported", Quote, "second2"),
            (true, _) when p.Contains("CITED PAPER [3]") => Answer("supported", Invented, "second3"),
            (true, _) when p.Contains("CITED PAPER [4]") => Answer("partially_supported", Quote, "second4"),
            _ => Answer("supported", Quote, "should not be asked"),
        });

        var results = await CitationSupportChecker.CheckAsync(chat, Enumerable.Range(1, 6).Select(Cited).ToList(),
            Enumerable.Range(1, 6).Select(n => Paper(n)).ToList(), secondCheck: true);

        var second = chat.Prompts.Where(IsSecond).ToList();
        Assert.Equal(3, second.Count);
        Assert.All(new[] { 2, 3, 4 }, n => Assert.Single(second, p => p.Contains($"CITED PAPER [{n}]")));
        var byRef = results.ToDictionary(r => r.Reference);

        // Supported, "no verdict" and "insufficient evidence" stay as the first check left them.
        Assert.Equal((CitationSupportChecker.Supported, (string?)null, "first check"), (byRef[1].Verdict, byRef[1].SecondVerdict, byRef[1].ResolvedBy));
        Assert.Equal((CitationSupportChecker.Unverifiable, (string?)null), (byRef[5].Verdict, byRef[5].SecondVerdict));
        Assert.Equal((CitationSupportChecker.InsufficientEvidence, (string?)null), (byRef[6].Verdict, byRef[6].SecondVerdict));

        // A better verdict with a found quote replaces the first one and carries the second check's evidence.
        var up = byRef[2];
        Assert.Equal((CitationSupportChecker.Supported, Quote, true, "E1 (abstract)", "second2", "second check"),
            (up.Verdict, up.Quote, up.QuoteVerified, up.EvidenceLocation, up.Reason, up.ResolvedBy));
        Assert.Equal((CitationSupportChecker.Partial, CitationSupportChecker.Supported, Quote, "E1 (abstract)", "second2"),
            (up.FirstVerdict, up.SecondVerdict, up.SecondQuote, up.SecondEvidenceLocation, up.SecondReason));

        // A better verdict whose quote was not found changes nothing, but is kept on file.
        var refused = byRef[3];
        Assert.Equal((CitationSupportChecker.NotSupported, false, "first check", CitationSupportChecker.Unverifiable), (refused.Verdict, refused.QuoteVerified, refused.ResolvedBy, refused.SecondVerdict));

        // A misquoted first answer is lifted to a verified one, and the result is marked as verified.
        var lifted = byRef[4];
        Assert.Equal((CitationSupportChecker.Partial, Quote, true, "second4", "second check", CitationSupportChecker.Unverifiable),
            (lifted.Verdict, lifted.Quote, lifted.QuoteVerified, lifted.Reason, lifted.ResolvedBy, lifted.FirstVerdict));
    }

    [Fact]
    public async Task TheSecondCheckGetsTwiceAsManyExcerptsAsTheFirst()
    {
        string[] chunks = Enumerable.Range(1, 7).Select(i => $"Agent loops recover from faults through supervisor checks, section {i}.").ToArray();
        var chat = new FakeChatService().RespondsWith(_ => Answer("not_supported", "", "no"));

        await CitationSupportChecker.CheckAsync(chat, new[] { Cited(1) }, new[] { Paper(1, chunks) }, excerptsPerReference: 3, secondCheck: true);

        string first = chat.Prompts.Single(p => !IsSecond(p)), second = chat.Prompts.Single(IsSecond);
        Assert.Contains("E4:", first);
        Assert.DoesNotContain("E5:", first);
        Assert.Contains("E7:", second);
        Assert.DoesNotContain("E8:", second);
    }

    [Theory]
    [InlineData("I cannot answer that.")]
    [InlineData("""{"results":[]}""")]
    [InlineData("""{"other":1}""")]
    public async Task AnAnswerThatGivesNoVerdictIsNotCached(string raw)
    {
        var store = new CheckCache(new ReviewCache(new CacheOptions { Folder = Path.Join(_root, "cache") }, _root), "mistral-large-latest");
        var chat = new FakeChatService().Returns(raw);

        var r = Assert.Single(await CitationSupportChecker.CheckAsync(chat, new[] { Cited(1) }, new[] { Paper(1) }, cache: store));

        Assert.Equal("The model gave no verdict for this sentence.", r.Reason);
        string key = ReviewCache.Key(CitationSupportChecker.CheckPromptVersion, "mistral-large-latest", chat.Prompts.Single());
        Assert.False(store.Cache.TryGet<CitationSupportChecker.CachedAnswer>("citation-check", key, out _));
    }

    [Theory]
    [InlineData(false, "abstract only")]
    [InlineData(true, "full text")]
    public async Task ACheckThatThrowsIsUnverifiableAndNamesTheErrorTypeOnly(bool fullText, string basis)
    {
        var chat = new FakeChatService().Throws(new InvalidOperationException("secret detail"));
        var paper = fullText ? Paper(1, "Agent loops recover from faults through supervisor checks.") : Paper(1);

        var r = Assert.Single(await CitationSupportChecker.CheckAsync(chat, new[] { Cited(1) }, new[] { paper }));

        Assert.Equal((CitationSupportChecker.Unverifiable, basis, "Check failed: InvalidOperationException."), (r.Verdict, r.EvidenceBasis, r.Reason));
        Assert.Equal(("Agent loops recover from faults", CitationSupportChecker.Unverifiable), (r.AttributedText, r.FirstVerdict));
        Assert.False(r.QuoteVerified);
    }

    [Fact]
    public async Task ASecondCheckThatThrowsIsRecordedAndChangesNothing()
    {
        var chat = new FakeChatService().Returns(Answer("not_supported", "", "no")).Throws(new InvalidOperationException("boom"));

        var r = Assert.Single(await CitationSupportChecker.CheckAsync(chat, new[] { Cited(1) }, new[] { Paper(1) }, secondCheck: true));

        Assert.Equal((CitationSupportChecker.NotSupported, "first check"), (r.Verdict, r.ResolvedBy));
        Assert.Equal((CitationSupportChecker.Unverifiable, "Check failed: InvalidOperationException."), (r.SecondVerdict, r.SecondReason));
    }
}
