using System;
using System.Linq;
using FsCheck.Fluent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>The FsCheck generators (#813): they reach the vectors of both pools, shrink towards plainer text and report a shrunk failure.</summary>
public class FsFuzzTests
{
    [Fact]
    public void The_paper_text_reaches_latex_and_the_guard_vectors()
    {
        var texts = FsFuzz.CoverageSample(FsFuzz.PaperText.Generator);
        Assert.Contains(texts, t => t.Contains('\\'));
        Assert.Contains(texts, t => t.Contains("^^"));
        Assert.Contains(texts, t => t.Contains("zzurl"));
        Assert.Contains(texts, t => t.Contains("[5–3]"));
        Assert.Contains(texts, t => t.Contains('\u200B'));
        Assert.Contains(texts, t => Fuzz.HasLoneSurrogate(t));
        Assert.Contains(texts, t => t.Contains("<<<"));
        Assert.Contains(texts, t => t.Length == 0);
    }

    [Fact]
    public void Every_shrink_is_shorter_or_plainer()
    {
        foreach (string s in new[] { "\\input{x}", "a\u200Bb", "[5–3]", "zz" })
        {
            int Plainness(string t) => t.Count(c => c is >= 'a' and <= 'z');
            foreach (string smaller in FsFuzz.Shrink(s))
                Assert.True(smaller.Length < s.Length || (smaller.Length == s.Length && Plainness(smaller) > Plainness(s)), $"{Fuzz.Escape(smaller)} from {Fuzz.Escape(s)}");
        }
        Assert.Empty(FsFuzz.Shrink(""));
    }

    [Fact]
    public void A_failure_is_shrunk_and_printed_as_escapes()
    {
        if (FsFuzz.Replay != null) return;
        var e = Assert.ThrowsAny<Exception>(() =>
            FsFuzz.Check("demo", FsFuzz.PaperText, s => { if (s.Contains('\\')) throw new InvalidOperationException("boom"); }, 500));
        Assert.Contains("demo failed on \"\\u005C\"", e.Message);
        Assert.Contains("boom", e.Message);
        // The seed and gamma to replay; FsCheck adds a "Replay directly" line only when a later case failed.
        Assert.Matches(@"Falsifiable, after \d+ tests? \(\d+ shrinks?\) \(\d+,\d+\)", e.Message);
    }

    [Theory]
    [InlineData(38, false, "thirty-eight")]
    [InlineData(38, true, "thirty eight")]
    [InlineData(105, false, "one hundred and five")]
    [InlineData(2040, false, "two thousand and forty")]
    [InlineData(123456, false, "one hundred and twenty-three thousand four hundred and fifty-six")]
    public void Numbers_are_written_out_in_british_english(int n, bool spaced, string words) => Assert.Equal(words, FsFuzz.InWords(n, spaced));

    [Fact]
    public void The_numbers_reach_every_form_and_shrink_towards_plainer_ones()
    {
        var numbers = FsFuzz.CoverageSample(FsFuzz.AnyNumber.Generator);
        Assert.Contains(numbers, n => n.Digits.Contains(','));
        Assert.Contains(numbers, n => n.Digits.Contains('.'));
        Assert.Contains(numbers, n => n.Words.Contains(" point "));
        Assert.Contains(numbers, n => n.Words.Contains('-'));
        Assert.Contains(numbers, n => n.Words.Contains(" and "));
        Assert.Contains(numbers, n => n.SpacedTens && n.Whole is > 20 and < 100 && n.Whole % 10 != 0);
        Assert.Contains(numbers, n => char.IsUpper(n.Words[0]));
        var big = new FsFuzz.Spelled(1234, "5", true, true, true);
        Assert.Equal(("1,234.5", "1234.5"), (big.Digits, big.Value));
        // Each candidate drops one flourish or lowers the whole, so shrinking ends.
        Assert.All(FsFuzz.ShrinkSpelled(big), s => Assert.True(s != big && s.Whole <= big.Whole && s.Fraction.Length <= big.Fraction.Length));
        Assert.Empty(FsFuzz.ShrinkSpelled(new FsFuzz.Spelled(2, "", false, false, false)));
    }

    [Fact]
    public void The_number_of_cases_is_the_default_unless_the_variable_raises_it()
    {
        if (Environment.GetEnvironmentVariable(FsFuzz.MaxTestVariable) != null) return;
        Assert.Equal(1000, FsFuzz.MaxTest(1000));
    }
}
