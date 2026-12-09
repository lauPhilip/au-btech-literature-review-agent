using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Redesign step 11: the grey literature review's pages mirror the systematic review's. The paper's outline
/// (ReportOutline.Multivocal) and the pages themselves (Modules/Multivocal/Pages, read as source).
/// </summary>
public class MultivocalPagesTests
{
    private static string? Source(params string[] path)
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Join(root, "AuBtechReviewAgent.sln"))) root = Path.GetDirectoryName(root);
        return root == null ? null : File.ReadAllText(Path.Join(new[] { root, "AuBtechReviewAgent" }.Concat(path).ToArray()));
    }

    private static MultivocalPaperFile Paper(bool conclusion) => new()
    {
        Title = "Grey literature on agent safety",
        Results = new List<PaperResult>
        {
            new() { Kind = "theme", Question = "RQ1", Heading = "Guardrails", Field = "synthesis-1" },
            new() { Kind = "code", Question = "RQ2", Heading = "Kinds of sources", Field = "answer-RQ2" },
        },
        Conclusion = conclusion ? "Guardrails are the shared practice." : "",
    };

    [Fact]
    public void TheOutlineListsEveryResultUnderSectionFour()
    {
        var outline = ReportOutline.Multivocal(Paper(conclusion: true));

        Assert.Equal(new[] { "abstract", "s1", "s2", "s3", "s4", "s4-1", "s4-2", "s5", "s6", "declarations", "references", "appendix" }, outline.Select(e => e.Id));
        Assert.Equal("6 Conclusion", outline.Single(e => e.Id == ReportOutline.ConclusionId).Label);
        Assert.Equal("4.1 RQ1: Guardrails", outline.Single(e => e.Id == "s4-1").Label);
        Assert.Equal("4.2 Kinds of sources", outline.Single(e => e.Id == "s4-2").Label);
        Assert.Equal(2, outline.Single(e => e.Id == "s4-1").Level);
        Assert.Equal("7 Declarations", outline.Single(e => e.Id == "declarations").Label);
    }

    [Fact]
    public void WithoutAConclusionTheDeclarationsAreSectionSix()
    {
        var paper = Paper(conclusion: false);
        var outline = ReportOutline.Multivocal(paper);

        Assert.DoesNotContain(outline, e => e.Id == ReportOutline.ConclusionId);
        Assert.DoesNotContain(outline, e => e.Label.Contains("Summary for practitioners"));
        Assert.Equal(6, ReportOutline.DeclarationsNumber(paper));
        Assert.Equal("6 Declarations", outline.Single(e => e.Id == "declarations").Label);
    }

    [Fact]
    public void ThePaperPageGivesEverySectionItsOutlineId()
    {
        string? page = Source("Modules", "Multivocal", "Pages", "MultivocalPaperPage.razor");
        if (page == null) return; // not run from the repository (packaged tests)

        // The discussion and the conclusion are in their own component (issue #461).
        string? closing = Source("Modules", "Multivocal", "Pages", "MultivocalPaperClosing.razor");
        foreach (string id in new[] { "IntroductionId", "MethodologyId", "StudiesId", "ResultsId", "DeclarationsId", "ReferencesId" })
            Assert.Contains($"id=\"@AuBtechReviewAgent.ReportOutline.{id}\" data-report-section", page);
        Assert.Contains("AbstractId=\"@AuBtechReviewAgent.ReportOutline.AbstractId\"", page); // the abstract is on the front page
        foreach (string id in new[] { "DiscussionId", "ConclusionId" })
            Assert.Contains($"id=\"@AuBtechReviewAgent.ReportOutline.{id}\" data-report-section", closing);
        Assert.Contains("<MultivocalPaperClosing ", page);
        // The data appendix follows the references, drawn from the same tables as main.tex (issue #1445).
        string? appendix = Source("Modules", "Multivocal", "Pages", "MultivocalPaperAppendix.razor");
        Assert.Contains("<MultivocalPaperAppendix Input=\"input\" />", page);
        Assert.True(page!.IndexOf("<MultivocalPaperAppendix", StringComparison.Ordinal) > page.IndexOf("ReportOutline.ReferencesId", StringComparison.Ordinal));
        Assert.Contains("id=\"@AuBtechReviewAgent.ReportOutline.AppendixId\" data-report-section", appendix);
        Assert.Contains("MultivocalAppendix.Tables(Input)", appendix);
        Assert.Contains("<caption ", appendix);
        Assert.Contains("id=\"@AuBtechReviewAgent.ReportOutline.ResultId(k)\" data-report-section", page);
        // The page is on the output page every review shares (issue #1421): front page on screen, A4 sheets, the
        // contents list, the citation-check panel and one Download card.
        string? shell = Source("Components", "Paper", "ReportShell.razor");
        string? downloads = Source("Components", "Paper", "DownloadCard.razor");
        Assert.Contains("<ReportShell Outline=\"Outline\"", page);
        Assert.Contains("Multivocal=\"true\" OnPrint=\"PrintPaper\"", page);
        Assert.Contains("<ArticleFront Info=\"articleInfo\" OnScreen=\"true\"", page);
        Assert.Contains("<SelfCheckTable Result=\"selfCheck\" />", page); // the paper's self-check under the report (#1097)
        foreach (string part in new[] { "<ReportContents Entries=\"Outline\"", "<CitationCheckPanel ", "HideFromLarge=\"true\"", "<DownloadCard ", "data-paged-sheet" })
            Assert.Contains(part, shell);
        // Everything the old page offered is still there, in the Download card, and the toolbar holds no downloads.
        foreach (string kept in new[] { "/archive", "/main.tex", "/references.bib", "/references.ris", "/screened.ris", "/mlr-report/" })
        {
            Assert.Contains(kept, downloads);
            Assert.DoesNotContain(kept, page);
        }
        Assert.DoesNotContain("<VerdictBar", page);
        Assert.DoesNotContain("max-w-[8.5in]", page);
    }

    [Fact]
    public void TheMultivocalPagesUseTheThemeColours()
    {
        foreach (string file in new[] { "MultivocalPaperPage.razor", "MultivocalReportPage.razor", "MultivocalStart.razor", "MultivocalProgressPanel.razor" })
        {
            string? page = Source("Modules", "Multivocal", "Pages", file);
            if (page == null) return;
            Assert.DoesNotContain("text-gray-", page);
            Assert.DoesNotContain("border-gray-", page);
            Assert.DoesNotContain("ui-h2", page);
        }
    }
}
