using System.Text.RegularExpressions;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The overview paragraph written in code never opens a sentence on a numeral (issue #746, run 866a897b), names the
/// count of included studies once (issue #1340, run eba2ba51 named it in three sentences in a row), and names a theme
/// whose subsection could not be written (#1299, Tasarsu run 368c1e4c).
/// </summary>
public class OverviewWordingTests
{
    private static ThematicCodebook Book(int studies, int codes, int uncoded) => new()
    {
        Codes = Enumerable.Range(1, codes).Select(i => new ThematicCode { Id = $"C{i}", Reference = 1 + i % studies, Anchor = "verified finding" }).ToList(),
        Themes = new() { new Theme { Id = "T1", Name = "Recovery", Studies = Enumerable.Range(1, studies).ToList() } },
        Uncoded = Enumerable.Range(studies + 1, uncoded).Select(r => new UncodedStudy(r, "no finding.")).ToList(),
    };

    [Fact]
    public void TheCountsAreGivenAfterAnOfClause()
    {
        string text = ThematicSynthesis.Overview(Book(12, 36, 4), 16);

        Assert.Contains("The findings of the 16 included studies were synthesised thematically. Of these, 12 yielded 36 codes, grouped into 1 theme: Recovery (12 studies).", text);
        Assert.Contains("The other 4 were not placed in a theme; the reasons are listed in the evidence map.", text);
        Assert.Single(Regex.Matches(text, "16 included studies"));
        Assert.DoesNotContain("12 studies yielded", text);
        Assert.DoesNotContain(". 4 studies were not placed", text);
        Assert.EndsWith("Each theme is reported in its own subsection below, and the evidence map shows which studies contribute to which theme.", text);
    }

    [Fact]
    public void AThemeWhoseSubsectionCouldNotBeWrittenIsNamed()
    {
        var book = Book(12, 36, 0);
        book.Themes.Add(new Theme { Id = "T2", Name = "Evaluation Benchmarks and Performance Metrics", Studies = Enumerable.Range(1, 11).ToList() });
        book.Coverage.Add(new ThemeCoverage { ThemeId = "T1", FillPass = "not needed" });
        book.Coverage.Add(new ThemeCoverage { ThemeId = "T2", FillPass = ThematicSynthesis.UnwrittenTheme });

        string text = ThematicSynthesis.Overview(book, 12);

        Assert.Contains("The subsection on \"Evaluation Benchmarks and Performance Metrics\" could not be written, because the language model's answer failed the checks in code on every try; its studies are shown in the evidence map only.", text);
        Assert.EndsWith("Each other theme is reported in its own subsection below, and the evidence map shows which studies contribute to which theme.", text);

        book.Themes.Add(new Theme { Id = "T3", Name = "Operational Barriers and Adoption Challenges", Studies = new() { 1 } });
        book.Coverage.Add(new ThemeCoverage { ThemeId = "T3", FillPass = ThematicSynthesis.UnwrittenTheme });
        Assert.Contains("The subsections on \"Evaluation Benchmarks and Performance Metrics\" and \"Operational Barriers and Adoption Challenges\" could not be written", ThematicSynthesis.Overview(book, 12));
        book.Coverage[0].FillPass = ThematicSynthesis.UnwrittenTheme;
        Assert.Contains("The subsections on \"Recovery\", \"Evaluation Benchmarks and Performance Metrics\" and \"Operational Barriers and Adoption Challenges\" could not be written", ThematicSynthesis.Overview(book, 12));
    }

    [Theory]
    [InlineData(10, 1, 12, "Of the 12 included studies, 1 was not placed in a theme")]
    [InlineData(10, 1, 11, "The remaining study was not placed in a theme")]
    public void StudiesNotPlacedAreTheRestOnlyWhenTheCountsAddUp(int studies, int uncoded, int included, string expected) =>
        Assert.Contains(expected, ThematicSynthesis.Overview(Book(studies, 20, uncoded), included));

    [Fact]
    public void OneStudyIsNamedInTheSingular()
    {
        string text = ThematicSynthesis.Overview(Book(1, 1, 0), 1);

        Assert.Contains("The included study yielded 1 code, grouped into 1 theme", text);
    }

    [Theory]
    [InlineData(2, "Both included studies yielded 6 codes")]
    [InlineData(5, "The 5 included studies yielded 6 codes")]
    public void EveryStudyCodedIsNotCountedTwice(int studies, string expected)
    {
        string text = ThematicSynthesis.Overview(Book(studies, 6, 0), studies);

        Assert.Contains(expected, text);
        Assert.DoesNotContain($"Of the {studies} included studies, {studies}", text);
    }

    [Theory]
    [InlineData(1, 1, 0, 3)]
    [InlineData(2, 5, 1, 3)]
    [InlineData(12, 36, 4, 16)]
    public void NoSentenceOfTheOverviewOpensOnADigit(int studies, int codes, int uncoded, int included)
    {
        string text = ThematicSynthesis.Overview(Book(studies, codes, uncoded), included);

        Assert.DoesNotMatch(new Regex(@"(?:^|[.!?]\s+)\d"), text);
    }
}
