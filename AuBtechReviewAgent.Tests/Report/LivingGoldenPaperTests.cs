using System.Runtime.CompilerServices;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// A living review's paper, line for line (decision 0029, step L5): version 2 of the module kit's two-version living
/// run (LivingKit) writes its main.tex, which is compared with Golden/living-main.tex as the other kinds of review are.
/// What changes from run to run is blanked as for the multivocal paper, and so is the year the update searched from,
/// which is the current year; the version number in the title is kept. CI compiles the golden file with pdflatex.
/// </summary>
public class LivingGoldenPaperTests
{
    private static string GoldenPath([CallerFilePath] string here = "") => Path.Join(Path.GetDirectoryName(here)!, "Golden", "living-main.tex");

    internal static string Blank(string tex)
    {
        string year = DateTime.UtcNow.Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
        tex = tex.Replace("(version 2)", "(VERSION_TWO)").Replace($"from {year} on", "from YEAR on");
        return MultivocalGoldenPaperTests.Blank(tex).Replace("(VERSION_TWO)", "(version 2)");
    }

    [Fact]
    public async Task TheLivingReviewWritesTheSameMainTexAsBefore()
    {
        var run = await ModuleKit.RunAsync("systematic-living");
        string tex = Blank(ModuleKit.Text(run.Archive["main.tex"]));
        Assert.Contains(": a living systematic review (version 2)", tex);
        Assert.Contains(@"\section{" + LivingPaperText.ChangesHeading + "}", tex);
        Assert.Contains(LivingPaperText.HistoryCaption, tex);
        Assert.Contains(LivingMethodText.ChangesCaption, tex);
        Assert.Contains(PrismaLsrChecklist.Caption, tex);

        string path = GoldenPath();
        if (Environment.GetEnvironmentVariable("UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, tex);
        }
        string[] expected = File.ReadAllText(path).Replace("\r\n", "\n").Split('\n'), actual = tex.Split('\n');
        int line = Enumerable.Range(0, Math.Max(expected.Length, actual.Length))
            .FirstOrDefault(i => i >= expected.Length || i >= actual.Length || expected[i] != actual[i], -1);
        Assert.True(line < 0,
            $"main.tex of the living review differs from Golden/living-main.tex at line {line + 1}:\n" +
            $"  golden: {(line >= 0 && line < expected.Length ? expected[line] : "(end of file)")}\n" +
            $"  now:    {(line >= 0 && line < actual.Length ? actual[line] : "(end of file)")}\n" +
            "Only a deliberate change to the paper may change it, and then the golden file is regenerated in the same commit: " +
            "run this test with UPDATE_GOLDEN=1, look at the diff and commit it with the change.");
    }
}
