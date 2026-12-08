using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #984: an extracted finding writes out an acronym the paper defines, from the paper's own text.</summary>
public class AcronymExtractionTests
{
    private const string Definition = "Automotive software is validated with hardware-in-the-loop (HIL) rigs.";
    private const string Quote = "HIL-integrated agentic test pipelines exhibit 15-25 percentage point better fault coverage.";

    private static ReferencedPaper Paper(string definition) =>
        new(1, "p1", "Agentic validation of automotive software", "", new[] { definition, Quote }.Select((t, i) => new DocumentChunk("p1", i + 1, t)).ToList());

    private static string Answer(string value) =>
        $$"""{"studyType":"experiment","method":{"value":"not reported","quote":""},"sample":{"value":"not reported","quote":""},"keyFindings":[{"value":"{{value}}","quote":"{{Quote}}"}],"limitations":{"value":"not reported","quote":""},"appraisalCategory":"not_empirical","appraisal":[]}""";

    [Fact]
    public async Task AFindingWritesOutTheAcronymWithThePapersLongForm()
    {
        var chat = new FakeChatService().RespondsWith(_ => Answer("HIL-integrated pipelines gain 15-25 points of fault coverage."));
        var e = await StudyExtractor.ExtractAsync(chat, Paper(Definition));

        Assert.Equal("hardware-in-the-loop (HIL)-integrated pipelines gain 15-25 points of fault coverage.", Assert.Single(e.KeyFindings).Value);
        Assert.Equal("hardware-in-the-loop", e.Acronyms!["HIL"]);
        Assert.True(e.KeyFindings[0].QuoteVerified); // the quote is the paper's and is not changed
    }

    [Fact]
    public async Task APaperThatDefinesNothingKeepsTheFindingAsWritten()
    {
        var chat = new FakeChatService().RespondsWith(_ => Answer("HIL-integrated pipelines gain coverage."));
        var e = await StudyExtractor.ExtractAsync(chat, Paper("Automotive software is validated on rigs."));

        Assert.Equal("HIL-integrated pipelines gain coverage.", Assert.Single(e.KeyFindings).Value);
        Assert.Null(e.Acronyms);
    }

    [Fact]
    public void AnExtractionWrittenOutAlreadyIsNotChangedAgain()
    {
        var e = new StudyExtraction { KeyFindings = { new EvidencedValue { Value = "HIL rigs gain coverage." }, new EvidencedValue { Value = "HIL rigs cost less." } } };
        StudyExtractor.WriteOutAcronyms(e, Paper(Definition));
        StudyExtractor.WriteOutAcronyms(e, Paper(Definition));
        Assert.Equal("hardware-in-the-loop (HIL) rigs gain coverage.", e.KeyFindings[0].Value);
        Assert.Equal("HIL rigs cost less.", e.KeyFindings[1].Value); // once per study, so once per cell of Table A.2 (#1153)
    }
}
