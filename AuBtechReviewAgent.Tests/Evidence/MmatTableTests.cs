using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>The MMAT table lists only appraised studies; the non-empirical ones are named in a note under it.</summary>
public class MmatTableTests
{
    private static StudyExtraction Study(int n, string category, string? error = null) =>
        new() { ReferenceNumber = n, AppraisalCategory = category, Error = error };

    [Fact]
    public void NonEmpiricalStudiesAreLeftOutButFailedExtractionsStay()
    {
        Assert.False(MethodsSectionWriter.ShowInAppraisalTable(Study(1, "not_empirical")));
        Assert.True(MethodsSectionWriter.ShowInAppraisalTable(Study(2, "quantitative_nonrandomized")));
        Assert.True(MethodsSectionWriter.ShowInAppraisalTable(Study(3, "", error: "timeout")));
    }

    [Fact]
    public void TheNoteNamesTheLeftOutStudiesWithRanges()
    {
        var studies = new[]
        {
            Study(1, "not_empirical"), Study(2, "qualitative"), Study(4, "not_empirical"), Study(5, "not_empirical"),
            Study(10, "not_empirical"), Study(11, "not_empirical"), Study(13, "not_empirical"), Study(14, "not_empirical"),
            Study(15, "not_empirical"), Study(16, "not_empirical"),
        };
        string note = MethodsSectionWriter.NotAppraisedNote(studies, "-");
        Assert.Equal("Not shown: 9 studies ([1], [4], [5], [10], [11] and [13]-[16]) were classified as non-empirical (for example reviews or position papers), to which MMAT does not apply.", note);
    }

    [Fact]
    public void TheNoteEndsWithAndBeforeTheLastStudyWhenTheLastTwoAreNeighbours()
    {
        // Issue #131: a real run printed "[2], [4]--[6], [8], [10] and [12], [13]".
        var studies = new[] { 2, 4, 5, 6, 8, 10, 12, 13 }.Select(n => Study(n, "not_empirical"));
        Assert.Equal("Not shown: 8 studies ([2], [4]\u2013[6], [8], [10], [12] and [13]) were classified as non-empirical (for example reviews or position papers), to which MMAT does not apply.",
            MethodsSectionWriter.NotAppraisedNote(studies));
        Assert.Contains("([3] and [4])", MethodsSectionWriter.NotAppraisedNote(new[] { Study(3, "not_empirical"), Study(4, "not_empirical") }));
    }

    [Fact]
    public void NoNoteWhenEveryStudyIsAppraised()
    {
        Assert.Equal("", MethodsSectionWriter.NotAppraisedNote(new[] { Study(1, "qualitative") }));
        Assert.StartsWith("Not shown: 1 study ([7]) was", MethodsSectionWriter.NotAppraisedNote(new[] { Study(7, "not_empirical") }));
    }

    [Fact]
    public void SectionThreePointsToTheAppendixTablesThatExist()
    {
        // Issue #139: the tables moved to the appendix, so the text of section 3 names them.
        Assert.Equal("", MethodsSectionWriter.AppendixPointer(0, null));
        Assert.Equal("Table A.1 in the appendix lists each included study.", MethodsSectionWriter.AppendixPointer(2, null));
        Assert.Equal("Table A.1 in the appendix lists each included study.", MethodsSectionWriter.AppendixPointer(2, Array.Empty<StudyExtraction>()));
        Assert.EndsWith("Table A.2 gives the data extracted from each study.", MethodsSectionWriter.AppendixPointer(1, new[] { Study(1, "not_empirical") }));
        string all = MethodsSectionWriter.AppendixPointer(2, new[] { Study(1, "qualitative"), Study(2, "not_empirical") });
        Assert.Contains("Table A.2 gives the data extracted from each study, and Table A.3 the quality appraisal", all);
    }

    // Issue #148: a study with neither an abstract nor a full text is not called non-empirical.

    [Theory]
    [InlineData(" ")]
    [InlineData("Document Classification: Article")]
    [InlineData("Document Classification: Conference Paper")]
    [InlineData("No abstract metadata available.")]
    public async Task AStudyWithNoTextIsNotSentToTheModel(string abstractText)
    {
        var chat = new FakeChatService().RespondsWith(_ => throw new InvalidOperationException("the model should not be asked"));
        var paper = new ReferencedPaper(9, "p9", "Agents in the loop", abstractText, Array.Empty<DocumentChunk>());
        var e = await StudyExtractor.ExtractAsync(chat, paper);

        Assert.Empty(chat.Prompts);
        Assert.Null(e.Error);
        Assert.Equal(StudyExtractor.NotAppraised, e.AppraisalCategory);
        Assert.Equal(StudyExtractor.NoText, e.EvidenceBasis);
        Assert.Equal("not reported", e.Method.Value);
        Assert.Empty(e.Appraisal);
        Assert.StartsWith("Not extracted or appraised", e.Note);
    }

    [Fact]
    public void AStudyWithNoTextIsNamedApartFromTheNonEmpiricalOnes()
    {
        Assert.False(MethodsSectionWriter.ShowInAppraisalTable(Study(2, StudyExtractor.NotAppraised)));
        Assert.Equal("Not shown: 1 study ([2]) was not appraised, because neither an abstract nor a full text was available.",
            MethodsSectionWriter.NotAppraisedNote(new[] { Study(1, "qualitative"), Study(2, StudyExtractor.NotAppraised) }));
        Assert.Equal("Not shown: 2 studies ([1] and [4]) were classified as non-empirical (for example reviews or position papers), to which MMAT does not apply. " +
                     "Neither an abstract nor a full text was available for 2 studies ([2] and [3]), so they were not appraised.",
            MethodsSectionWriter.NotAppraisedNote(new[] { Study(1, "not_empirical"), Study(2, StudyExtractor.NotAppraised), Study(3, StudyExtractor.NotAppraised), Study(4, "not_empirical") }));
        Assert.EndsWith("Neither an abstract nor a full text was available for 1 study ([2]), so it was not appraised.",
            MethodsSectionWriter.NotAppraisedNote(new[] { Study(1, "not_empirical"), Study(2, StudyExtractor.NotAppraised) }));
        Assert.Equal("", MethodsSectionWriter.NotAppraisedNote(new[] { Study(1, "qualitative") }));
        foreach (int n in new[] { 0, 1, 3 })
            Assert.Null(ReviewWriter.NumeralOpeningProblem(MethodsSectionWriter.NotAppraisedNote(
                new[] { Study(9, "not_empirical") }.Concat(Enumerable.Range(1, n).Select(i => Study(i, StudyExtractor.NotAppraised)))), "the MMAT note"));
    }

    [Fact]
    public void TheMethodsTextCountsStudiesWithNoTextApart()
    {
        string text = MethodsSectionWriter.DataAndAppraisal(new[] { Study(1, "not_empirical"), Study(2, StudyExtractor.NotAppraised) }, "test-model");
        Assert.Contains("1 was classified as non-empirical", text);
        Assert.Contains("For 1 study, neither an abstract nor a full text was found, so nothing was extracted from it and it was not appraised.", text);
        Assert.DoesNotContain("neither an abstract", MethodsSectionWriter.DataAndAppraisal(new[] { Study(1, "not_empirical") }, "test-model"));
    }
}
