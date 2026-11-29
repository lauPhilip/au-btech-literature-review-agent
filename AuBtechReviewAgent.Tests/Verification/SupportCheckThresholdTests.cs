using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The limits of the citation check, held at both sides of each edge (issue #783, docs/mutation-testing.md): the
/// shortest quote, the shortest part of a quote with gaps, the clause lengths that decide what a reference is judged
/// on, and the widest range of references that [a-b] expands to.
/// </summary>
public class SupportCheckThresholdTests
{
    private const string Fox = "The quick brown fox jumps over the lazy dog.";
    private const string Agents = "Agents recover quickly from faults. Supervisors check every call before it runs.";

    [Theory]
    [InlineData("over the lazy dog", false)]   // 14 letters
    [InlineData("fox jumps over the", true)]   // 15 letters
    public void AQuoteNeedsAtLeastFifteenLettersAndDigits(string quote, bool found) =>
        Assert.Equal(found, CitationSupportChecker.QuoteOccursIn(quote, Fox));

    [Theory]
    [InlineData("Agents recover quickly from faults... zzzzzzzzz", true)]    // 9 letters: ignored, not looked for
    [InlineData("Agents recover quickly from faults... zzzzzzzzzz", false)]  // 10 letters: a part that must be found
    public void EachPartOfAQuoteWithGapsNeedsAtLeastTenLetters(string quote, bool found) =>
        Assert.Equal(found, CitationSupportChecker.QuoteOccursIn(quote, Agents));

    [Fact]
    public void AClauseOfFourWordsIsKeptAndOneOfThreeIsWidenedToTheSentenceSoFar()
    {
        Assert.Equal("agents log many calls", CitationSupportChecker.AttributedClause("Loops recover from faults [1] and agents log many calls [2].", 2));
        Assert.Equal("Loops recover from faults and agents log calls", CitationSupportChecker.AttributedClause("Loops recover from faults [1] and agents log calls [2].", 2));
    }

    [Fact]
    public void AClauseThatIsStillShortAfterWideningFallsBackToTheWholeSentence()
    {
        Assert.Equal("Many good studies agree", CitationSupportChecker.AttributedClause("Many good studies agree [3] that loops recover.", 3));
        Assert.Equal("Many studies agree that loops recover.", CitationSupportChecker.AttributedClause("Many studies agree [3] that loops recover.", 3));
        Assert.Equal("Studies show that loops recover.", CitationSupportChecker.AttributedClause("Studies [3] show that loops recover.", 3));
    }

    [Theory]
    [InlineData("Loops recover [1] and fail often.", "and fail often")]
    [InlineData("Loops recover [1] and fail.", null)]
    public void TextAfterTheLastMarkerIsAnInterpretationOnlyFromThreeWords(string sentence, string? tail) =>
        Assert.Equal(tail, CitationSupportChecker.UnattributedTail(sentence));

    [Fact]
    public void ARangeExpandsUpToFiftyReferencesAndNoFurther()
    {
        Assert.Equal(Enumerable.Range(1, 50), CitationSupportChecker.ReferencesIn("[1-50]"));
        Assert.Empty(CitationSupportChecker.ReferencesIn("[1-51]"));
    }

    [Theory]
    [InlineData("[3-9]", new[] { 3, 4, 5, 6, 7, 8, 9 })]
    [InlineData("[3–5]", new[] { 3, 4, 5 })]
    [InlineData("[5-5]", new[] { 5 })]
    [InlineData("[1, 3-4]", new[] { 1, 3, 4 })]
    [InlineData("[9-3]", new int[0])]
    public void RangesExpandInOrderAndABackwardRangeIsIgnored(string marker, int[] expected) =>
        Assert.Equal(expected, CitationSupportChecker.ReferencesIn(marker));
}
