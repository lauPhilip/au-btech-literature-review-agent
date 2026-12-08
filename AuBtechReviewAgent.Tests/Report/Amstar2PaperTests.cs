using System.Text.RegularExpressions;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #849: a whole offline run, and what its main.tex says of itself against AMSTAR 2 and ROBIS.</summary>
public class Amstar2PaperTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "amstar-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    [Fact]
    public async Task TheSelfAppraisalSitsBeforeThePrismaChecklistAndClaimsNothingTheRunDidNotDo()
    {
        string tex = await ReviewPaperTests.SystematicMainTexAsync(_root);

        int prismaS = tex.IndexOf(@"\caption{PRISMA-S checklist for the search}", StringComparison.Ordinal);
        int amstar = tex.IndexOf(@"\caption{Self-appraisal against AMSTAR 2}", StringComparison.Ordinal);
        int prisma = tex.IndexOf(@"\caption{PRISMA 2020 checklist}", StringComparison.Ordinal);
        Assert.True(prismaS > 0 && amstar > prismaS && prisma > amstar, "AMSTAR 2 sits after PRISMA-S and PRISMA 2020 still ends the paper");

        string table = tex[amstar..prisma];
        var rows = Regex.Matches(table, @"^(\d+)(\*?) & ", RegexOptions.Multiline);
        Assert.Equal(Enumerable.Range(1, 16).Select(i => i.ToString()), rows.Select(m => m.Groups[1].Value));
        Assert.Equal(7, rows.Count(m => m.Groups[2].Value == "*"));
        // The fake run searched one database, screened with a model alone and rated no answer: no row may be Yes.
        Assert.DoesNotContain(" & Yes:", table);
        Assert.Contains("4* & Comprehensive literature search strategy", table);
        Assert.Matches(@"5 & Study selection in duplicate & [^\n]*& No: the model screened every record", table);

        // ROBIS: four domains, one sentence each, and each reference once.
        Assert.Equal(4, Regex.Matches(table, @"\\textit\{\d\. ").Count);
        Assert.Single(Regex.Matches(tex.Replace(@"\allowbreak{}", ""), Regex.Escape("doi:10.1136/bmj.j4008")));
        Assert.Single(Regex.Matches(tex.Replace(@"\allowbreak{}", ""), Regex.Escape("doi:10.1016/j.jclinepi.2015.06.005")));
    }

    [Fact]
    public async Task TheLimitationsOfTheReviewNameTheCriticalWeaknessesOnceAndNeverInThePublishersCopies()
    {
        string tex = await ReviewPaperTests.SystematicMainTexAsync(_root);

        Assert.Single(Regex.Matches(tex, "Read against AMSTAR 2 \\(Shea et al\\., 2017\\)"));
        Assert.DoesNotContain("No second person screened the records.", tex);
        Assert.Single(Regex.Matches(tex, "the review has 2 critical weaknesses"));
        int limits = tex.IndexOf("Read against AMSTAR 2", StringComparison.Ordinal);
        int appendix = tex.IndexOf(@"\section*{Appendix}", StringComparison.Ordinal);
        Assert.True(limits > 0 && limits < appendix, "the weaknesses are in the limitations, before the appendix");
        // No sentence of the self-appraisal is printed twice anywhere in the paper.
        var sentences = tex.Split('\n').Select(l => l.Trim()).ToList();
        foreach (var s in new[] { "No meta-analysis was done, and the risk of bias due to missing results was not assessed.",
                                  "The protocol was written before the search but not registered or published." })
            Assert.Equal(1, sentences.Count(x => x == s));
    }
}
