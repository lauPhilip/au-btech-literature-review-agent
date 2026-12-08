using System.Collections.Generic;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #809: Table A.1's summary, written at screening from the abstract, said "51.2% to 72.7% among five LLMs" while
/// the extraction from the full text said "49.06%-72.72% ... 7 LLMs". Code leaves the disagreeing sentence out. Issue #1182:
/// a study read from its abstract is checked against the abstract, and a record with no text gets no summary.
/// </summary>
public class SummaryAgainstExtractionTests
{
    private const string Disagreeing = "Top models behave unsafely in 51.2% to 72.7% of safety-vulnerable tasks among five LLMs. The study builds a benchmark of coding agents.";

    private static IncludedPaperMetricRow Row(string summary) => new() { ReferenceNumber = 3, Summary = summary };

    private static StudyExtraction Extraction(string basis = "full text", bool verified = true) => new()
    {
        ReferenceNumber = 3,
        EvidenceBasis = basis,
        Sample = new EvidencedValue { Value = "7 LLMs", Quote = "We evaluate 7 LLMs on the benchmark.", QuoteVerified = verified },
        KeyFindings = { new EvidencedValue { Value = "Unsafe in 49.06%-72.72% of tasks", Quote = "unsafe behavior in 49.06%-72.72% of tasks", QuoteVerified = verified } },
    };

    [Fact]
    public void A_figure_that_the_full_text_does_not_contain_leaves_its_sentence_out_and_is_noted()
    {
        var row = Row(Disagreeing);
        Assert.Equal(1, SummaryAgainstExtraction.Apply(new[] { row }, new[] { Extraction() }));
        Assert.Equal("The study builds a benchmark of coding agents.", row.Summary);
        Assert.Contains("51.2", row.SummaryNote);
        Assert.Contains("72.7", row.SummaryNote);
        Assert.Contains(Disagreeing, row.SummaryNote);
    }

    [Fact]
    public void A_summary_whose_figures_the_extraction_contains_is_kept()
    {
        var row = Row("Unsafe behavior in 49.06%-72.72% of tasks among 7 LLMs.");
        Assert.Equal(0, SummaryAgainstExtraction.Apply(new[] { row }, new[] { Extraction() }));
        Assert.Null(row.SummaryNote);
    }

    [Theory]
    [InlineData("abstract only", true)]
    [InlineData("full text", false)]
    public void Only_a_full_text_extraction_with_verified_values_is_used(string basis, bool verified)
    {
        var row = Row(Disagreeing);
        Assert.Equal(0, SummaryAgainstExtraction.Apply(new[] { row }, new[] { Extraction(basis, verified) }));
        Assert.Equal(Disagreeing, row.Summary);
    }

    [Theory]
    [InlineData("abstract only", "We test agents on a benchmark of tasks.", "The study builds a benchmark of coding agents.")]
    [InlineData("abstract only", "Top models behave unsafely in 51.2% to 72.7% of tasks among five LLMs.", Disagreeing)]
    [InlineData("abstract only", "", SummaryAgainstExtraction.NoAbstract)]
    [InlineData("abstract only", "Document Classification: Article", SummaryAgainstExtraction.NoAbstract)]
    [InlineData("no text", null, SummaryAgainstExtraction.NoAbstract)]
    public void A_study_read_from_its_abstract_or_from_nothing_keeps_only_what_the_abstract_shows(string basis, string? abstractText, string summary)
    {
        var row = Row(Disagreeing);
        var abstracts = abstractText == null ? null : new Dictionary<int, string> { [3] = abstractText };
        SummaryAgainstExtraction.Apply(new[] { row }, new[] { Extraction(basis, verified: false) }, abstracts);
        Assert.Equal(summary, row.Summary);
        Assert.Equal(summary != Disagreeing, row.SummaryNote?.Contains(Disagreeing) == true);
    }

    [Fact]
    public void A_summary_with_only_disagreeing_sentences_says_so()
    {
        var row = Row("Unsafe in 51.2% of tasks.");
        SummaryAgainstExtraction.Apply(new[] { row }, new List<StudyExtraction> { Extraction() });
        Assert.Equal(SummaryAgainstExtraction.NothingLeft, row.Summary);
        Assert.Contains("51.2", row.SummaryNote);
    }
}
