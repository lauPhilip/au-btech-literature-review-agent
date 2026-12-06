using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The paper of a review with both pools (block I-6), on the module kit's whole formal run: the method, the data with
/// a flow of two arms, the theme notes, the references and the archive cover both pools, and a source that rests on
/// its abstract alone is marked where it is cited.
/// </summary>
public class MultivocalFormalPaperTests
{
    private static async Task<(KitRun Run, string Tex)> Paper()
    {
        var run = await ModuleKit.RunAsync("multivocal-formal");
        return (run, ModuleKit.Text(run.Archive[MultivocalPaper.MainTexFile]));
    }

    [Fact]
    public async Task TheMethodCoversTheFormalPoolInCode()
    {
        var (_, tex) = await Paper();

        Assert.Contains("The formal pool was searched in 1 academic database (OpenAlex), the bibliographic databases of the systematic review", tex);
        Assert.Contains("1 was set aside as duplicates by identifier, DOI or title", tex);
        Assert.Contains("Scopus / ScienceDirect: not run (needs a key this server does not have).", tex);
        Assert.Contains("Grey and academic sources were screened with the same criteria, steps and answer format", tex);
        Assert.Contains("Every included grey source was scored on the 20 items", tex);
        Assert.Contains("with the Mixed Methods Appraisal Tool (MMAT, 2018), not with Table 7", tex);
        Assert.Contains("1 rests on a full text and 1 on the abstract alone", tex);
        Assert.Contains("The quality threshold applies to grey sources only", tex);
        Assert.Contains("Each finding was labelled in code as grey or formal literature", tex);
    }

    [Fact]
    public async Task TheDataSectionHasAFlowWithAnArmForEachPool()
    {
        var (_, tex) = await Paper();

        Assert.Contains("The grey searches found 2 sources and the academic databases returned 4 records, of which 2 were set aside before screening.", tex);
        Assert.Contains("Screening covered 2 grey sources and 2 academic sources, and included", tex);
        Assert.Contains("Grey literature found: 2", tex);
        Assert.Contains("Academic records found: 4", tex);
        Assert.Contains("Appraised with MMAT: 2", tex);
        Assert.Contains("of which on the abstract only: 1", tex);
        Assert.Contains(@"\legend{1st tier, 2nd tier, 3rd tier, academic}", tex);
        Assert.Contains("{Academic literature}", tex);
    }

    [Theory]
    [InlineData(0, 0, "Screening covered 0 grey sources and 0 academic sources, and included 0 and 0 of them, in that order; ")]
    [InlineData(1, 1, "Screening covered 1 grey source and 1 academic source, and included 1 and 0 of them, in that order; ")]
    [InlineData(5, 3, "Screening covered 5 grey sources and 3 academic sources, and included 1 and 0 of them, in that order; ")]
    public void TheScreenedClauseOpensOnAWordAndAgreesWithEachCount(int grey, int formal, string expected)
    {
        string clause = MultivocalFormalText.ScreenedClause(grey, formal, Math.Min(grey, 1), 0);
        Assert.Equal(expected, clause);
        Assert.Null(ReviewWriter.NumeralOpeningProblem(clause, "the data text"));
    }

    [Theory]
    [InlineData(0, null, null, null)]
    [InlineData(1, " The quality check recorded 1 source as an opinion piece,", " The map's \"Other\" value was given to 1 finding; it is listed under its question", " Of the values, 1 fit no theme; it is listed with the reason.")]
    [InlineData(3, " The quality check recorded 3 sources as opinion pieces,", " The map's \"Other\" value was given to 3 findings; they are listed under their question", " Of the values, 3 fit no theme; they are listed with the reason.")]
    public void TheOpinionNotCodedAndUnthemedSentencesOpenOnWords(int n, string? opinion, string? notCoded, string? unthemed)
    {
        var input = MultivocalPaperTests.Input();
        input.Quality.Sources.ForEach(x => x.Argument = null);
        input.Quality.Sources.AddRange(Enumerable.Range(0, n).Select(i => new GreyQuality { Address = $"https://example.org/{i}", Outcome = "Passed", Argument = new GreyArgument() }));
        input.Synthesis.NotCoded.Clear();
        input.Synthesis.Unassigned.Clear();
        if (n > 0) input.Synthesis.NotCoded.Add(new NotCodedValue { Question = "RQ1", Attribute = "Practice", Findings = Enumerable.Range(0, n).Select(i => $"F{i}").ToList() });
        input.Synthesis.Unassigned.AddRange(Enumerable.Range(0, n).Select(i => new UnassignedFinding { Finding = $"F{i}", Reason = "fits none" }));

        string text = string.Join(" ", MultivocalReporter.MethodSections(input).SelectMany(x => x.Blocks).Select(b => b.Text));

        foreach (var (expected, absent) in new[] { (opinion, "opinion piece"), (notCoded, "\"Other\" value"), (unthemed, "fit no theme") })
            if (expected == null) Assert.DoesNotContain(absent, text);
            else Assert.Contains(expected, text);
        foreach (string sentence in new[] { opinion, notCoded, unthemed }.OfType<string>())
            Assert.Null(ReviewWriter.NumeralOpeningProblem(sentence, "the method"));
    }

    [Fact]
    public async Task EachThemeNoteSaysWhichPoolsItRestsOn()
    {
        var (_, tex) = await Paper();

        Assert.Matches(@"What this theme rests on: 3 sources~\\cite\{[^,}]+,[^,}]+,[^,}]+\} \(1 grey and 2 academic\)", tex);
        Assert.Contains("with a mean quality of the grey sources of", tex);
    }

    [Fact]
    public async Task FormalSourcesAreCitedAsInTheSystematicReviewAndTheAbstractOnlyOneIsMarked()
    {
        var (run, tex) = await Paper();

        Assert.Contains(@"} Doe, J., \& Lee, K. (2025). Context summaries for LLM agents.", tex); // its key is that of references.bib
        Assert.Contains($"(abstract only: no open full text was found, so the review read the abstract)", tex);
        string bib = ModuleKit.Text(run.Archive[GreyReferences.BibFile]);
        Assert.Contains("@article{doe2025context,", bib);
        Assert.Contains("@misc{", bib); // the grey source keeps its own entry
        Assert.Contains("KW  - formal literature", ModuleKit.Text(run.Archive[GreyReferences.ScreenedFile]));
        Assert.Contains(@"AI-GENERATED MULTIVOCAL LITERATURE REVIEW", tex);
    }

    [Fact]
    public void TheMethodNamesADatabaseWhoseRawAnswerWasNotKept()
    {
        var kept = new GreySearchLog { Source = "openalex", Formal = true, Returned = 20, RawFile = "SourceResponses/formal-openalex-1.json" };
        var failed = new GreySearchLog { Source = "crossref", Formal = true, Error = "timed out" };
        var notKept = new[]
        {
            new GreySearchLog { Source = "scopus", Formal = true, Returned = 20 },
            new GreySearchLog { Source = "ieee", Formal = true, Returned = 20 },
        };

        Assert.Equal("Each raw answer was saved as received, with its SHA-256 fingerprint.", MultivocalFormalText.RawAnswersSentence(new[] { kept, failed }));
        string sentence = MultivocalFormalText.RawAnswersSentence(notKept.Append(kept));
        Assert.StartsWith("Each raw answer was saved as received, with its SHA-256 fingerprint, except those of ", sentence);
        Assert.Contains(SourceCatalog.DisplayNameFor("scopus") + " and " + SourceCatalog.DisplayNameFor("ieee") + ", which were not kept.", sentence);
    }
}
