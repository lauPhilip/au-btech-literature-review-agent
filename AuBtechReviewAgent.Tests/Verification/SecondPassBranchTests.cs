using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The branches of the second repair pass that only the removal in code decides (issue #783, docs/mutation-testing.md):
/// whether a sentence that is still not supported loses only its citation or is deleted, what is cleaned up when it is
/// deleted, and the two cases where nothing is changed and the log says why.
/// </summary>
public class SecondPassBranchTests
{
    private const string Field = "synthesis";

    private static CitationSupportResult Result(int index, string sentence, int reference, string verdict, string? quote = null, string reason = "") =>
        new() { Field = Field, SentenceIndex = index, Sentence = sentence, Reference = reference, Verdict = verdict, Quote = quote, Reason = reason };

    private static SecondPassResult Remove(string text, params CitationSupportResult[] results) =>
        CitationRepairer.RemoveUnsupported(new() { (Field, text) }, results.ToList());

    [Fact]
    public void ASentenceWithAnotherCitationLosesOnlyTheCitationAndIsLogged()
    {
        const string text = "Loops recover from faults [1], and agents log calls [2].";

        var result = Remove(text,
            Result(0, text, 1, CitationSupportChecker.NotSupported, "a quote", "the page is about pricing"),
            Result(0, text, 2, CitationSupportChecker.Supported));

        // Issue #1194: the clause only [1] backed goes with it.
        const string after = "Agents log calls [2].";
        Assert.Equal(after, Assert.Single(result.Fields).Text);
        var log = Assert.Single(result.Repairs);
        Assert.Equal(("drop_citation", 2, text, after, "[1] not_supported"), (log.Action, log.Pass, log.Before, log.After, log.InitialVerdicts));
        Assert.Equal(new[] { 1 }, log.FlaggedReferences);
        Assert.StartsWith("Still not supported after the repair; the citation was removed and the sentence kept", log.Note);
        var removed = Assert.Single(result.Removed);
        Assert.Equal(new RemovedCitation(Field, text, 1, CitationSupportChecker.NotSupported, "a quote", "the page is about pricing", SentenceDeleted: false), removed);
        var kept = Assert.Single(result.Results);
        Assert.Equal((2, after, 0), (kept.Reference, kept.Sentence, kept.SentenceIndex));
    }

    [Fact]
    public void ASentenceWithNoOtherCitationIsDeletedWithItsCitation()
    {
        const string text = "First point holds [2]. Loops recover [1]. Last point holds [3].";

        var result = Remove(text,
            Result(0, "First point holds [2].", 2, CitationSupportChecker.Supported),
            Result(1, "Loops recover [1].", 1, CitationSupportChecker.NotSupported, "q", "r"),
            Result(2, "Last point holds [3].", 3, CitationSupportChecker.Supported));

        Assert.Equal("First point holds [2]. Last point holds [3].", Assert.Single(result.Fields).Text);
        var log = Assert.Single(result.Repairs);
        Assert.Equal(("delete", "Loops recover [1].", ""), (log.Action, log.Before, log.After));
        Assert.StartsWith("Still not supported after the repair, and no other citation backs the claim", log.Note);
        Assert.True(Assert.Single(result.Removed).SentenceDeleted);
        Assert.Equal(new[] { (2, 0), (3, 1) }, result.Results.Select(r => (r.Reference, r.SentenceIndex)));
    }

    [Theory]
    [InlineData("First point holds [2]. Loops recover [1]. Last point holds [3].", "First point holds [2]. Last point holds [3].")]
    [InlineData("First point holds [2].  Loops recover [1].\tLast point holds [3].", "First point holds [2]. Last point holds [3].")]
    [InlineData("First point holds [2]. Loops recover [1].\nLast point holds [3].", "First point holds [2].\nLast point holds [3].")]
    [InlineData("Loops recover [1]. Next point holds [2].", "Next point holds [2].")]
    [InlineData("First point holds [2]. Loops recover [1].", "First point holds [2].")]
    public void DeletingASentenceLeavesNoDoubleSpaceTrailingSpaceOrEdgeSpace(string text, string expected) =>
        Assert.Equal(expected, Assert.Single(Remove(text, Result(0, "Loops recover [1].", 1, CitationSupportChecker.NotSupported)).Fields).Text);

    [Fact]
    public void KeepingASentenceDoesNotTidyTheSpacesOfTheRestOfTheText()
    {
        const string text = "Note  the gap. Loops recover from faults [1], and agents log calls [2].";

        var result = Remove(text, Result(1, "Loops recover from faults [1], and agents log calls [2].", 1, CitationSupportChecker.NotSupported));

        Assert.Equal("Note  the gap. Agents log calls [2].", Assert.Single(result.Fields).Text);
    }

    [Fact]
    public void ACitationThatIsNotInTheSentenceLeavesItUnchangedAndSaysSo()
    {
        const string text = "Loops recover from faults [2], and agents log calls [3].";
        var results = new List<CitationSupportResult> { Result(0, text, 1, CitationSupportChecker.NotSupported) };

        var result = CitationRepairer.RemoveUnsupported(new() { (Field, text) }, results);

        Assert.Equal(text, Assert.Single(result.Fields).Text);
        var log = Assert.Single(result.Repairs);
        Assert.Equal(("not applied", 2, text, text), (log.Action, log.Pass, log.Before, log.After));
        Assert.Equal(new[] { 1 }, log.FlaggedReferences);
        Assert.Equal("Still not supported after the repair, but removing the citation left the sentence unchanged; the sentence keeps its verdict.", log.Note);
        Assert.Empty(result.Removed);
        Assert.Same(results, result.Results);
    }

    [Theory]
    [InlineData("synthesis", "Another sentence entirely [2].")]
    [InlineData("missing", "Loops recover from faults [1], and agents log calls [2].")]
    public void ASentenceThatIsNotInTheSectionTextIsLeftAloneAndLogged(string resultField, string fieldText)
    {
        const string text = "Loops recover from faults [1], and agents log calls [2].";
        var bad = Result(0, text, 1, CitationSupportChecker.NotSupported);
        bad.Field = resultField;

        var result = CitationRepairer.RemoveUnsupported(new() { (Field, fieldText) }, new() { bad });

        Assert.Equal(fieldText, Assert.Single(result.Fields).Text);
        var log = Assert.Single(result.Repairs);
        Assert.Equal(("not applied", 2, text, text), (log.Action, log.Pass, log.Before, log.After));
        Assert.Equal("The sentence was not found in the section text.", log.Note);
        Assert.Empty(result.Removed);
    }
}
