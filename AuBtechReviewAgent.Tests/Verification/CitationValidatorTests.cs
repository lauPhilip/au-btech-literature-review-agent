using System.Text.RegularExpressions;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

public class CitationValidatorTests
{
    [Fact]
    public void RemovesOutOfRangeMarker()
    {
        var result = CitationValidator.ValidateAndStrip("As shown [56].", 53, "discussionItem");

        Assert.Equal("As shown .", result.CleanedText);
        var stripped = Assert.Single(result.Stripped);
        Assert.Equal("56", stripped.InvalidMarker);
        Assert.Equal("discussionItem", stripped.Field);
        Assert.Equal(53, stripped.ReferenceListSize);
        FsFuzz.Check(nameof(RemovesOutOfRangeMarker), LedgerGen.CitedTexts, t =>
        {
            var cleaned = CitationValidator.ValidateAndStrip(t.Text, t.References, "field").CleanedText;
            var kept = CitationSupportChecker.ReferencesIn(cleaned);
            Assert.All(kept, n => Assert.InRange(n, 1, t.References));
            var singles = Regex.Matches(t.Text, @"\[([^\]]*)\]").SelectMany(m => m.Groups[1].Value.Split(", "))
                .Where(p => int.TryParse(p, out int n) && n >= 1 && n <= t.References).Select(int.Parse);
            Assert.Empty(singles.Except(kept));
        }, 1000, t => t.ToString());
    }

    [Theory]
    [InlineData("Fault isolation improves [3].", 5, "Fault isolation improves [3].", "")]
    [InlineData("Last [53].", 53, "Last [53].", "")]
    [InlineData("Has [3] marker.", 0, "Has [3] marker.", "")]
    [InlineData("", 10, "", "")]
    [InlineData("   ", 10, "   ", "")]
    [InlineData("Zero [0].", 5, "Zero .", "0")]
    [InlineData("Both [2, 75] agree.", 53, "Both [2] agree.", "75")]
    [InlineData("See [2 , 75].", 53, "See [2].", "75")]
    [InlineData("Nope [99, 100].", 53, "Nope .", "99 100")]
    [InlineData("A [1] and B [99] and C [2].", 3, "A [1] and B  and C [2].", "99")]
    [InlineData("Wide [2-60].", 10, "Wide .", "2-60")]
    [InlineData("Inside [2-4].", 10, "Inside [2-4].", "")]
    [InlineData("Dash [2–4, 9].", 5, "Dash [2–4].", "9")]
    [InlineData("Falling [5-3].", 10, "Falling .", "5-3")]
    [InlineData("Zero [0-2].", 10, "Zero .", "0-2")]
    public void KeepsMarkersInRangeAndStripsTheOthers(string text, int references, string cleaned, string strippedMarkers)
    {
        var result = CitationValidator.ValidateAndStrip(text, references, "field");

        Assert.Equal(cleaned, result.CleanedText);
        Assert.Equal(strippedMarkers, string.Join(" ", result.Stripped.Select(s => s.InvalidMarker)));
        Assert.All(result.Stripped, s => Assert.Equal(("field", references), (s.Field, s.ReferenceListSize)));
        if (references > 0) Assert.All(CitationSupportChecker.ReferencesIn(result.CleanedText), n => Assert.InRange(n, 1, references));
    }
}
