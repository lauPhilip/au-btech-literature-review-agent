using System.Text.RegularExpressions;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #966: the report page shows "What this review did not assess" and the AMSTAR 2 table from the code that writes them
/// into main.tex, and every pointer the page prints leads to a part the page has, or says it is in the downloadable paper.
/// </summary>
public class PaperPagePointersTests
{
    /// <summary>A run with every part: a protocol, two databases, a search table, extraction, appraisal and certainty.
    /// Without seed studies the search table is Table A.4 in main.tex, the number the page gives its cited boxes.</summary>
    private static readonly AmstarFacts Full = new()
    {
        HasQuestions = true, HasCriteria = true, HasProtocol = true, Databases = 2, ChainingDone = true,
        ScreenedRecords = 40, RecordsWithReason = 40, DualScreened = 10, ScreeningKappa = 0.8, HumanReviewed = 5, HumanOverrides = 1,
        Included = 6, Extracted = 6, Appraised = 5, HasCertainty = true, FundingDeclared = true,
        SearchTable = "Table A.4", ExtractionTable = "Table A.2", AppraisalTable = "Table A.3",
    };

    private static string? Root()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Join(root, "AuBtechReviewAgent.sln"))) root = Path.GetDirectoryName(root);
        return root;
    }

    /// <summary>Every section component of the paper page, as one text.</summary>
    private static string? PaperPage(string root) => PageSource.WithHeadings(string.Join("\n",
        Directory.GetFiles(Path.Join(root, "AuBtechReviewAgent", "Components", "Pages"), "SpecMatrix*.razor").OrderBy(f => f, StringComparer.Ordinal).Select(File.ReadAllText)));

    [Fact]
    public void ThePageAndMainTexTakeTheAmstarTextFromTheSameCode()
    {
        var rows = Amstar2Checklist.Rows(Full);
        string latex = Amstar2Checklist.Latex(rows, Full, "tab:A.9", s => s);
        Assert.Contains(Amstar2Checklist.RobisIntro, latex);
        Assert.Contains(Amstar2Checklist.Note, latex);
        foreach (var row in rows)
            Assert.Contains($"{row.Question} & ", latex);

        if (Root() is not { } root) return; // not run from the repository (packaged tests)
        string amstar = File.ReadAllText(Path.Join(root, "AuBtechReviewAgent", "Components", "Pages", "SpecMatrixAmstar.razor"));
        foreach (string shared in new[] { "Amstar2Checklist.Rows(facts)", "Amstar2Checklist.RobisDomains(facts)", "Amstar2Checklist.StatusText(row)",
                     "Amstar2Checklist.RobisIntro", "Amstar2Checklist.Note", "PrismaReviewEngine.NamesFor(state)", "names.Search, names.Extraction, names.Appraisal" })
            Assert.Contains(shared, amstar);
        // No second copy of the text on the page.
        Assert.DoesNotContain("advise against a score", amstar);
        Assert.DoesNotContain("answered in one sentence", amstar);
    }

    [Fact]
    public void ThePageAndMainTexTakeWhatWasNotAssessedFromTheSameCode()
    {
        if (Root() is not { } root) return;
        string page = PaperPage(root)!;
        string archive = File.ReadAllText(Path.Join(root, "AuBtechReviewAgent", "Report", "PrismaReviewEngine.Archive.cs"));

        Assert.Contains("MethodsSectionWriter.NotAssessed(certainty != null)", archive);
        Assert.Contains("MethodsSectionWriter.NotAssessed(Page.certainty != null)", page);
        Assert.Contains("@AuBtechReviewAgent.MethodsSectionWriter.NotAssessedHeading</h3>", page);
        Assert.DoesNotContain("did not compute effect measures", page);
        // The sensitivity sentence names a part the page has.
        Assert.Contains(ReportHeadings.Certainty, MethodsSectionWriter.NotAssessed(true));
        Assert.Contains(">" + ReportHeadings.Certainty + "</h3>", page);
    }

    [Fact]
    public void AWhereTheMainTexOnlyHasIsMarkedAndNoTableNumberIsReusedOnThePage()
    {
        Assert.Equal(ReportHeadings.Search + " (Methodology); Table A.4" + Amstar2Checklist.OnlyInPaper,
            Amstar2Checklist.WhereOnPage(ReportHeadings.Search + " (Methodology); Table A.4", "Table A.2", "Table A.3"));
        Assert.Equal(ReportHeadings.SelectionOnPage + " (Methodology); " + ReportHeadings.ReviewLimitations + " (Discussion)",
            Amstar2Checklist.WhereOnPage(ReportHeadings.Selection + " (Methodology); " + ReportHeadings.ReviewLimitations + " (Discussion)", null, null));
        Assert.Equal(ReportHeadings.Certainty + " (Conclusion)",
            Amstar2Checklist.WhereOnPage(ReportHeadings.Certainty + " (Methodology); " + ReportHeadings.CertaintyTable, null, null));
        Assert.Equal("screened.ris in the run archive", Amstar2Checklist.WhereOnPage("screened.ris in the run archive", null, null));
        // A run without extraction has no Table A.2 on the page, so main.tex's is marked.
        Assert.EndsWith(Amstar2Checklist.OnlyInPaper, Amstar2Checklist.WhereOnPage("Table A.2", null, null));
    }

    [Fact]
    public void EveryPointerOfTheAmstarTableResolvesOnThePage()
    {
        if (Root() is not { } root) return;
        string page = PaperPage(root)!
            .Replace("@AuBtechReviewAgent.MethodsSectionWriter.NotAssessedHeading", MethodsSectionWriter.NotAssessedHeading);
        string downloads = File.ReadAllText(Path.Join(root, "AuBtechReviewAgent", "Components", "Paper", "DownloadCard.razor"));
        var headings = Regex.Matches(page, @"<h[23][^>]*>(.*?)</h[23]>").Select(m => m.Groups[1].Value)
            .Concat(PaperDeclarations.Placeholders().Select(p => p.Heading)).ToList(); // the page heads them with @current.Heading

        Assert.Contains("<SpecMatrixAmstar Page=\"Page\" />", page);
        foreach (var row in Amstar2Checklist.Rows(Full).Where(r => r.Where.Length > 0))
            foreach (string part in Amstar2Checklist.WhereOnPage(row.Where, Full.ExtractionTable, Full.AppraisalTable).Split("; "))
            {
                if (part.EndsWith(Amstar2Checklist.OnlyInPaper, StringComparison.Ordinal)) continue;
                var file = Regex.Match(part, @"^(\S+) in the run archive$");
                if (file.Success) { Assert.Contains("/" + file.Groups[1].Value, downloads); continue; }
                var table = Regex.Match(part, @"^Table (A\.\d|\d\.\d)$");
                if (table.Success)
                {
                    Assert.NotEqual("A.4", table.Groups[1].Value); // the page's Table A.4 is the cited boxes
                    Assert.Contains($"Table {table.Groups[1].Value}:", page);
                    continue;
                }
                var section = Regex.Match(part, @"^(.+?)(?: \((\w+)\))?$");
                string heading = section.Groups[1].Value;
                Assert.True(headings.Any(h => h.Contains(heading, StringComparison.Ordinal)), $"item {row.Item}: the page has a heading \"{heading}\"");
                if (section.Groups[2].Success)
                    Assert.True(headings.Any(h => h.EndsWith(". " + section.Groups[2].Value, StringComparison.Ordinal)), $"item {row.Item}: the page has a section \"{section.Groups[2].Value}\"");
            }
    }
}
