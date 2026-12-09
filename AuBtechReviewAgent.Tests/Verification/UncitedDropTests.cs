using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #1194 (El-Attar run dd375a23): the repair dropped [3], the sentence's only citation, and the printed sentence
/// still said "a controlled experiment reports", with nothing to point to. A drop or rewrite that leaves no citation is
/// not applied while the sentence still reads as a finding; the second pass then removes the sentence.
/// </summary>
public class UncitedDropTests
{
    private const string Sentence = "The challenges theme qualifies the performance theme, because a controlled experiment reports generalization limitations for ransomware, insider threats and advanced persistent threats [3].";
    private const string NotSupported = """{"results":[{"sentence":1,"verdict":"not_supported","excerpt":"E1","quote":"","reason":"no interpretive claim"}]}""";

    private static Task<GroundingResult> Repair(string answer)
    {
        var chat = new FakeChatService().RespondsWith(p => !p.Contains("You are correcting citations") ? NotSupported : answer);
        var paper = new ReferencedPaper(3, "doc3", "Ransomware detection", "", new[] { new DocumentChunk("doc3", 1, "Generalization to insider threats remains limited.") });
        return Grounding.CheckAndRepairAsync(chat, new() { ("synthesis-1", Sentence) }, new[] { paper },
            new Dictionary<int, IReadOnlyList<string>>(), 3, new GroundingOptions(Parallelism: 1, SecondCheck: false, Repair: true, SenseCheck: false));
    }

    [Fact]
    public async Task DroppingTheOnlyCitationOfAFindingIsNotApplied()
    {
        var result = await Repair("""{"repairs":[{"id":1,"action":"drop_citation","reason":"keeps the sentence"}]}""");

        var first = result.Repairs.First();
        Assert.Equal("not applied", first.Action);
        Assert.StartsWith("The proposed drop citation leaves the sentence with no citation, yet it still reads as a finding of a source", first.Note);
        Assert.DoesNotContain(result.Fields, f => f.Text.Contains("a controlled experiment reports", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUncitedRewriteThatStillReportsIsNotAppliedButAReadingIs()
    {
        var reports = await Repair("""{"repairs":[{"id":1,"action":"rewrite","sentence":"A controlled experiment reports generalization limitations.","reason":"r"}]}""");
        Assert.Equal("not applied", reports.Repairs.First().Action);

        var reading = await Repair("""{"repairs":[{"id":1,"action":"rewrite","sentence":"The challenges theme qualifies the performance theme.","reason":"r"}]}""");
        Assert.Equal("rewrite", reading.Repairs.First().Action);
        Assert.Equal("The challenges theme qualifies the performance theme.", Assert.Single(reading.Fields).Text);
    }
}
