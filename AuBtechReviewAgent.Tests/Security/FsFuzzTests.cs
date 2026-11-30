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
        var texts = FsFuzz.PaperText.Generator.Sample(3000, 40);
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

    [Fact]
    public void The_number_of_cases_is_the_default_unless_the_variable_raises_it()
    {
        if (Environment.GetEnvironmentVariable(FsFuzz.MaxTestVariable) != null) return;
        Assert.Equal(1000, FsFuzz.MaxTest(1000));
    }
}
