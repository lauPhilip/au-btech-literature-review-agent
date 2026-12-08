using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>The records per source: every returned record is in one bucket, and the table says so.</summary>
public class SourceCountsTests
{
    private static ReviewState State()
    {
        var state = new ReviewState();
        state.SearchLogs.Add(new PlatformSearchLog { SourceName = "OpenAlex", PapersFound = 5 });
        state.SearchLogs.Add(new PlatformSearchLog { SourceName = "OpenAlex", PapersFound = 3 });
        state.SearchLogs.Add(new PlatformSearchLog { SourceName = "arXiv API", PapersFound = 4 });
        state.RemovedBeforeScreening.Add(new("a", "t", "OpenAlex", "q", 2020, RemovedRecord.Duplicate));
        state.RemovedBeforeScreening.Add(new("b", "t", "OpenAlex", "q", 1990, RemovedRecord.OutsideYearRange));
        state.RemovedBeforeScreening.Add(new("c", "t", "arXiv API", "q", 2021, RemovedRecord.OverCap));
        state.RemovedBeforeScreening.Add(new("d", "t", "arXiv API", "q", 2021, RemovedRecord.Duplicate));
        return state;
    }

    [Fact]
    public void EachSourceAddsUpAndKeepsTheOrderOfTheSearchLog()
    {
        var rows = SourceCounts.From(State());
        Assert.Equal(new[] { "OpenAlex", "arXiv API" }, rows.Select(r => r.Source));
        Assert.Equal(new SourceCountRow("OpenAlex", 8, 1, 1, 0), rows[0]);
        Assert.Equal(6, rows[0].WentOn);
        Assert.Equal(2, rows[1].WentOn);
        Assert.Equal(8, rows.Sum(r => r.WentOn));
    }

    [Fact]
    public void TheTableHasATotalRowAndALabelAndNothingWithoutASearch()
    {
        string tex = SourceCounts.Latex(SourceCounts.From(State()), "tab:A.5", PaperLatex.Escape);
        Assert.Contains(@"\label{tab:A.5}", tex);
        Assert.Contains("All sources & 12 & 2 & 1 & 1 & 8", tex);
        Assert.Contains(@"arXiv & 4 & 1 & 0 & 1 & 2\\", tex);
        Assert.DoesNotContain("could not be screened", tex);
        Assert.Contains("The model call failed for 1 of the records sent to screening, so it could not be screened, and 7 records were screened.",
            SourceCounts.Latex(SourceCounts.From(State()), "tab:A.5", PaperLatex.Escape, 1));
        Assert.Equal("", SourceCounts.Latex(SourceCounts.From(new ReviewState()), "tab:A.5", PaperLatex.Escape));
    }
}
