using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// The earlier reviews as background references (issue #1025): numbered after the included studies, cited only in the
// rationale, kept only when the rationale still cites them after the check, and renumbered without gaps.
public class BackgroundReferencesTests
{
    private static IncludedPaperMetricRow Included(int n, string title, string? doi = null) =>
        new() { ReferenceNumber = n, Title = title, Doi = doi, ApaCitation = $"Author{n}, A. (2024). {title}." };

    private static PriorReview Review(string id, string title, string author, int year, string? doi = null) => new()
    {
        PaperId = id, Title = title, Authors = new() { author }, Year = year, Venue = "Renewable and Sustainable Energy Reviews", Doi = doi,
        Abstract = $"This review of {title.ToLowerInvariant()} covers 40 studies.", Kept = true,
    };

    [Fact]
    public void EarlierReviewsAreNumberedAfterTheStudiesInReferenceOrderAndAnIncludedOneIsLeftOut()
    {
        var included = new[] { Included(1, "Battery tractors in the field", "10.1000/inc"), Included(2, "Electric farm machinery: a review") };
        var kept = new List<PriorReview>
        {
            Review("W3", "Tractor electrification pathways", "Zhou, Li", 2022),
            Review("W1", "Electric farm machinery: a review", "Berg, Anna", 2021),
            Review("W2", "Same DOI as a study", "Adams, Bo", 2020, "10.1000/INC"),
            Review("W4", "Electrifying agriculture", "Adams, Carl", 2023),
        };

        var (rows, papers) = BackgroundReferences.Build(kept, included);

        Assert.Equal(new[] { ("W4", 3), ("W3", 4) }, rows.Select(r => (r.PaperId, r.ReferenceNumber)));
        Assert.All(rows, r => Assert.Equal(BackgroundReferences.Origin, r.Origin));
        Assert.Equal(new[] { 3, 4 }, papers.Select(p => p.ReferenceNumber));
        Assert.False(papers[0].HasFullText);
        string block = BackgroundReferences.PromptBlock(rows, papers);
        Assert.Contains("EARLIER REVIEWS (background references [3] to [4])", block);
        Assert.Contains("Cite them ONLY in the rationale", block);
        Assert.Contains(PromptSafety.OpenTag + " (abstract of reference 3)", block);
        Assert.Equal("", BackgroundReferences.PromptBlock(new List<IncludedPaperMetricRow>(), new List<ReferencedPaper>()));
        Assert.Empty(BackgroundReferences.Build(null, included).Rows);
    }

    [Fact]
    public void OnlyTheCitedOnesAreKeptAndRenumberedAndNoOtherPartCitesThem()
    {
        var rows = new List<IncludedPaperMetricRow> { Included(3, "R3"), Included(4, "R4"), Included(5, "R5") };
        var fields = new List<(string Field, string Text)>
        {
            ("rationaleItem", "Earlier reviews mapped battery tractors [5] and their costs [1, 5]. One also covered policy [3-4]."),
            ("theme1", "Costs fell on family farms [2, 4]."),
            ("discussionItem", "This agrees with [1-2]."),
        };
        var checks = new List<CitationSupportResult> { new() { Field = "rationaleItem", Reference = 5 }, new() { Field = "theme1", Reference = 2 } };

        var kept = BackgroundReferences.KeepCited(fields, rows, includedCount: 2, checks);

        Assert.Equal(new[] { ("R3", 3), ("R4", 4), ("R5", 5) }, kept.Select(r => (r.Title, r.ReferenceNumber)));
        Assert.Equal("Earlier reviews mapped battery tractors [5] and their costs [1, 5]. One also covered policy [3, 4].", fields[0].Text);
        Assert.Equal("Costs fell on family farms [2].", fields[1].Text);
        Assert.Equal("This agrees with [1-2].", fields[2].Text);

        rows = new List<IncludedPaperMetricRow> { Included(3, "R3"), Included(4, "R4"), Included(5, "R5") };
        fields = new() { ("rationaleItem", "An earlier review mapped battery tractors [5]. Costs matter [1].") };
        kept = BackgroundReferences.KeepCited(fields, rows, includedCount: 2, checks);
        Assert.Equal(("R5", 3), (Assert.Single(kept).Title, kept[0].ReferenceNumber));
        Assert.Equal("An earlier review mapped battery tractors [3]. Costs matter [1].", fields[0].Text);
        Assert.Equal(3, checks[0].Reference);
        Assert.Equal(2, checks[1].Reference);
    }

    [Theory]
    [InlineData(null, 0, null)]
    [InlineData(0, 0, "A separate search of OpenAlex for earlier reviews found none on the same subject. Earlier reviews are not included studies and are not counted in the flow diagram.")]
    [InlineData(1, 1, "A separate search of OpenAlex for earlier reviews kept 1 on the same subject, judged from its title and abstract. The introduction cites 1 of them as background [3]. Earlier reviews are not included studies and are not counted in the flow diagram.")]
    [InlineData(3, 2, "A separate search of OpenAlex for earlier reviews kept 3 on the same subject, judged from their titles and abstracts. The introduction cites 2 of them as background [3–4]. Earlier reviews are not included studies and are not counted in the flow diagram.")]
    [InlineData(2, 0, "A separate search of OpenAlex for earlier reviews kept 2 on the same subject, judged from their titles and abstracts. The introduction cites none of them. Earlier reviews are not included studies and are not counted in the flow diagram.")]
    public void TheMethodsSayWhatTheSearchForEarlierReviewsFoundAndCited(int? kept, int cited, string? expected)
    {
        var found = kept == null ? null : Enumerable.Range(0, kept.Value).Select(i => Review($"W{i}", $"Review {i}", "Berg, Anna", 2021)).ToList();
        var citedRows = Enumerable.Range(0, cited).Select(i => Included(3 + i, $"R{i}")).ToList();
        Assert.Equal(expected, BackgroundReferences.MethodsSentence(found, citedRows));
    }
}
