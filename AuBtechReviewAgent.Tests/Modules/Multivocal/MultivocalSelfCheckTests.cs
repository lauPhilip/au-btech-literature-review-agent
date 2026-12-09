using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// The multivocal paper checks itself once its citations are checked (issue #1097): the kit's grey run and its run with
// both pools each leave self-check.json in the archive, with every shared check, read as a multivocal paper reads: the
// questions answered in code are left to that code, and a web page is not noted for lacking a DOI or a venue. The paper
// page loads the saved file, and a folder without one has none.
public class MultivocalSelfCheckTests
{
    [Theory]
    [InlineData("multivocal", "1 of 1 source cited; 1 theme rests on one source.")]
    [InlineData("multivocal-formal", "1 of 3 sources cited; [2] and [3] not.")]
    public async Task AFinishedRunChecksItsOwnPaper(string module, string coverage)
    {
        var run = await ModuleKit.RunAsync(module);

        var file = JsonSerializer.Deserialize<PaperSelfCheckFile>(run.Archive[PaperSelfCheckFile.FileName])!;
        Assert.Equal(13, file.Checks.Count);
        Assert.Equal(coverage, file.Checks.Single(c => c.Id == "coverage").Summary);
        Assert.Equal(CheckOutcome.Pass, file.Checks.Single(c => c.Id == "numbers").Outcome);
        Assert.Equal(CheckOutcome.Pass, file.Checks.Single(c => c.Id == "citation-check").Outcome);
        var parts = file.Checks.Single(c => c.Id == "parts");
        Assert.Contains(parts.Evidence, e => e.Part == MultivocalPaper.LimitationsHeading);
        Assert.Equal("All 1 question has a cited answer.", file.Checks.Single(c => c.Id == "answers").Summary);
        var references = file.Checks.Single(c => c.Id == "references");
        Assert.DoesNotContain(references.Evidence, e => e.Detail is "No DOI." or "No venue." && e.Text == "[1]");
        Assert.Equal(file.SummaryLine, MultivocalSelfCheck.Load(run.Folder)?.SummaryLine);
        Assert.Null(MultivocalSelfCheck.Load(System.IO.Path.GetTempPath()));
    }
}
