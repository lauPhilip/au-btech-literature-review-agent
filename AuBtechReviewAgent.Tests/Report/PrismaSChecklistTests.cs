using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>The PRISMA-S table: every item has a status from the ledger, and what an unattended run does not do is said so.</summary>
public class PrismaSChecklistTests
{
    private static PrismaSFacts Full => new()
    {
        Databases = 3, Searches = 6, DatedSearches = 6, ChainingRequested = true, ChainingLookUps = 4, SeedStep = true,
        IdentifiedRecords = 40, CountsAddUp = true, SearchTable = "Table A.5", CountsTable = "Table A.6", SeedTable = "Table A.4",
    };

    private static ChecklistRow Row(PrismaSFacts f, string item) => PrismaSChecklist.Rows(f).Single(r => r.Item == item);

    [Fact]
    public void ThereAreSixteenItemsInTheOrderOfPrismaS()
    {
        var rows = PrismaSChecklist.Rows(Full);
        Assert.Equal(Enumerable.Range(1, 16).Select(i => i.ToString()), rows.Select(r => r.Item));
        Assert.Equal("Peer review of the search", rows[13].Topic);
        Assert.Equal("Deduplication", rows[15].Topic);
    }

    [Fact]
    public void WhatAnUnattendedSystematicRunDoesNotDoIsMarkedNotDoneWithTheReason()
    {
        foreach (var item in new[] { "3", "4", "6", "7", "14" })
        {
            var row = Row(Full, item);
            Assert.Equal(ChecklistStatus.NotDone, row.Status);
            Assert.NotEmpty(row.Reason);
        }
        Assert.Contains("no person saw them", Row(Full, "14").Reason);
        Assert.Contains("a person approved or edited them", Row(Full with { StringsReviewed = true }, "14").Reason);
    }

    [Fact]
    public void DatesAreReportedOnlyWhenEverySearchHasADayOnFile()
    {
        Assert.Equal(ChecklistStatus.Reported, Row(Full, "13").Status);
        var row = Row(Full with { DatedSearches = 4 }, "13");
        Assert.Equal(ChecklistStatus.InPart, row.Status);
        Assert.Contains("a day for 4 of 6 searches", row.Reason);
    }

    [Fact]
    public void CitationSearchingFollowsTheLookUpsInTheLedger()
    {
        Assert.Equal(ChecklistStatus.Reported, Row(Full, "5").Status);
        Assert.Contains("Table A.4", Row(Full, "5").Where);
        Assert.Equal(ChecklistStatus.InPart, Row(Full with { ChainingLookUps = 0 }, "5").Status);
        Assert.Equal(ChecklistStatus.NotDone, Row(Full with { ChainingLookUps = 0, ChainingRequested = false }, "5").Status);
    }

    [Fact]
    public void TotalsNeedCountsThatAddUpAndNoSearchMeansNothingIsClaimed()
    {
        Assert.Equal(ChecklistStatus.Reported, Row(Full, "15").Status);
        Assert.Equal(ChecklistStatus.InPart, Row(Full with { CountsAddUp = false }, "15").Status);
        var none = new PrismaSFacts();
        foreach (var item in new[] { "1", "8", "9", "13", "15", "16" }) Assert.Equal(ChecklistStatus.NotDone, Row(none, item).Status);
        Assert.Equal(ChecklistStatus.NotApplicable, Row(Full with { Databases = 1 }, "2").Status);
    }

    [Fact]
    public void FactsAreFilledFromTheLedger()
    {
        var state = new ReviewState { SearchStringsReviewed = true, CitationChainingRequested = true, Stats = { TotalIdentified = 7 } };
        state.SearchLogs.Add(new PlatformSearchLog { SourceName = "OpenAlex", Timestamp = "2026-11-02 10:00:00 UTC", PapersFound = 7 });
        state.SearchLogs.Add(new PlatformSearchLog { SourceName = "Crossref", Timestamp = "", PapersFound = 0 });
        state.SearchLogs.Add(new PlatformSearchLog { SourceName = "OpenAlex (citation chaining)", Timestamp = "2026-11-03 10:00:00 UTC" });
        var f = PrismaSFacts.From(state, "Table A.5", null, null);
        Assert.Equal(2, f.Databases);
        Assert.Equal((2, 1), (f.Searches, f.DatedSearches));
        Assert.Equal(1, f.ChainingLookUps);
        Assert.True(f.CountsAddUp && f.StringsReviewed);
    }

    [Fact]
    public void TheTableIsLatexWithItsReferenceAndLinkedTables()
    {
        string tex = PrismaSChecklist.Latex(PrismaSChecklist.Rows(Full), "tab:A.7", PaperLatex.Escape);
        Assert.Contains(@"\label{tab:A.7}", tex);
        Assert.Contains("PRISMA-S checklist for the search", tex);
        Assert.Contains("10.1186/s13643-020-01542-z", tex.Replace(@"\allowbreak{}", ""));
        Assert.Contains(@"Table~\ref{tab:A.5}", tex);
    }
}
