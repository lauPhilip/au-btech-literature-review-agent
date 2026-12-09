using System.Text.RegularExpressions;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #848: a whole offline run, and how its main.tex reports the synthesis to SWiM.</summary>
public class SwimPaperTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "swim-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    [Fact]
    public async Task TheMethodsNameEachSwimItemAndTheTableSitsBeforeTheSelfAppraisal()
    {
        string tex = await ReviewPaperTests.SystematicMainTexAsync(_root);

        string methods = Regex.Match(tex, @"\\subsection\{" + ReportHeadings.Swim + @"\}.*?(?=\\subsection|\\section)", RegexOptions.Singleline).Value;
        Assert.NotEmpty(methods);
        Assert.Equal(Enumerable.Range(1, 9).Select(i => i.ToString()), Regex.Matches(methods, @"SWiM item (\d),").Select(m => m.Groups[1].Value));
        Assert.True(tex.IndexOf(@"\subsection{" + ReportHeadings.SynthesisMethods + @"}", StringComparison.Ordinal) < tex.IndexOf(@"\subsection{" + ReportHeadings.Swim + @"}", StringComparison.Ordinal));

        int prismaS = tex.IndexOf(@"\caption{PRISMA-S checklist for the search}", StringComparison.Ordinal);
        int swim = tex.IndexOf(@"\caption{SWiM items for the synthesis}", StringComparison.Ordinal);
        int amstar = tex.IndexOf(@"\caption{Self-appraisal against AMSTAR 2}", StringComparison.Ordinal);
        int prisma = tex.IndexOf(@"\caption{PRISMA 2020 checklist}", StringComparison.Ordinal);
        Assert.True(prismaS > 0 && swim > prismaS && amstar > swim && prisma > amstar, "SWiM follows PRISMA-S, and PRISMA 2020 still ends the paper");

        string table = tex[swim..amstar];
        Assert.Equal(Enumerable.Range(1, 9).Select(i => i.ToString()), Regex.Matches(table, @"^(\d) & ", RegexOptions.Multiline).Select(m => m.Groups[1].Value));
        Assert.Contains("2 & Standardised metric and transformation methods & ", table);
        Assert.Matches(@"5 & Investigation of heterogeneity & [^\n]*& Not done by the tool", table);
        Assert.Single(Regex.Matches(tex.Replace(@"\allowbreak{}", ""), Regex.Escape("doi:10.1136/bmj.l6890")));
    }

    [Fact]
    public async Task NoSentenceOfTheSwimTextIsPrintedTwiceAndTheStatementsAreNotInThePublishersCopies()
    {
        string tex = await ReviewPaperTests.SystematicMainTexAsync(_root);
        var lines = tex.Split('\n').Select(l => l.Trim()).ToList();
        foreach (Match m in Regex.Matches(tex, @"SWiM item \d,[^.]*\."))
            Assert.Equal(1, lines.Count(l => l.Contains(m.Value, StringComparison.Ordinal)));
        Assert.Single(Regex.Matches(tex, "Campbell et al\\., 2020"));
        int publishers = tex.IndexOf("Publishers ask for the use of AI", StringComparison.Ordinal);
        Assert.True(publishers > 0);
        Assert.DoesNotContain("SWiM", tex[publishers..tex.IndexOf(@"\caption{RAISE points", StringComparison.Ordinal)]);
    }
}
