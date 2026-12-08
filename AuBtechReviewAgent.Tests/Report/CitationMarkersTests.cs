using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

public class CitationMarkersTests
{
    [Theory]
    [InlineData("Loops recover [1, 2, 3, 4].", "Loops recover [1–4].")]
    [InlineData("Audits help [4, 1, 3].", "Audits help [1, 3, 4].")]
    [InlineData("Twice [2, 2].", "Twice [2].")]
    [InlineData("Mixed [7, 3, 5, 4, 9].", "Mixed [3–5, 7, 9].")]
    [InlineData("Expanded [2-4, 6].", "Expanded [2–4, 6].")]
    [InlineData("Two [1, 2] and one [3].", "Two [1, 2] and one [3].")]
    [InlineData("Placed in no theme ([1], [4], [7], [8], [19] and [27]).", "Placed in no theme ([1, 4, 7, 8, 19, 27]).")]
    [InlineData("Agents plan [9], [2, 3], and [11].", "Agents plan [2, 3, 9, 11].")]
    [InlineData("As in both [2] and [5].", "As in both [2] and [5].")]
    [InlineData("A list [1], [0] and [3].", "A list [1], [0] and [3].")]
    [InlineData("Costs fall ([1]–[3], [6] and [11]).", "Costs fall ([1–3, 6, 11]).")]
    [InlineData("Costs fall [2] - [4].", "Costs fall [2–4].")]
    [InlineData("A falling pair [5]–[2].", "A falling pair [5]–[2].")]
    [InlineData("Pages [0]–[3].", "Pages [0]–[3].")]
    public void SortsDedupesAndRangesTheNumbersOfAMarker(string text, string expected) =>
        Assert.Equal(expected, CitationMarkers.Tidy(text));

    [Theory]
    [InlineData("The scale runs over [0, 1].")]
    [InlineData("A table [H] and a note [see 3].")]
    [InlineData("A falling range [5-2].")]
    public void LeavesAnythingThatIsNotAListOfReferenceNumbers(string text) =>
        Assert.Equal(text, CitationMarkers.Tidy(text));

    [Theory]
    [InlineData("Agents plan [9][2][11].", "Agents plan [2, 9, 11].")]
    [InlineData("Agents plan [9] [2].", "Agents plan [2, 9].")]
    [InlineData("Agents plan [9], [2, 3] and [11].", "Agents plan [2, 3, 9] and [11].")]
    [InlineData("Agents plan [4][2-3][4].", "Agents plan [2, 3, 4].")]
    public void MergesMarkersSideBySideIntoOne(string text, string expected) =>
        Assert.Equal(expected, CitationMarkers.MergeAdjacent(text));

    [Theory]
    [InlineData("A range [0, 1][2].")]
    [InlineData("Mixed [1][2,,3][4].")]
    [InlineData("Apart [1] and [2].")]
    public void LeavesGroupsThatAreNotAllReferenceMarkers(string text) =>
        Assert.Equal(text, CitationMarkers.MergeAdjacent(text));

    [Fact]
    public void TidyMergesThenRangesMarkersSideBySide() =>
        Assert.Equal("Agents plan [2–4, 9].", CitationMarkers.Tidy("Agents plan [9][4][2, 3]."));
}
