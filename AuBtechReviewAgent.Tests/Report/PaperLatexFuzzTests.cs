using System;
using System.Linq;
using FsCheck;
using FsCheck.Fluent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// FsCheck properties of <see cref="PaperLatex.Escape"/> (issue #813), which every text from a source, the model or a
/// user passes through on its way into main.tex. Whatever the text, the escaped form runs no command the escaper did not
/// write, as <see cref="LatexSafety"/> reads it; escaping it a second time keeps it safe; and plain words come out as
/// they went in. Each property runs 3,000 cases, under a second on CI; FSCHECK_MAXTEST runs more.
/// </summary>
public class PaperLatexFuzzTests
{
    private const int Cases = 3000;

    private static void Safe(string input, string escaped, string what)
    {
        if (LatexSafety.Problem(escaped) is { } problem)
            throw new InvalidOperationException($"{what} {problem}.\nEscaped: {Fuzz.Escape(escaped)}");
        // Only code adds the marks of an unconfirmed citation, and the text of a property holds none (#818).
        if (escaped.Contains(CitationMarkers.DaggerLatex, StringComparison.Ordinal) || escaped.Contains(CitationMarkers.DaggerWithNoteLatex, StringComparison.Ordinal))
            throw new InvalidOperationException($"{what} holds the dagger of an unconfirmed citation, which no one marked.\nEscaped: {Fuzz.Escape(escaped)}");
    }

    [Fact]
    public void Escaped_text_from_a_source_or_the_model_runs_no_command() =>
        FsFuzz.Check(nameof(Escaped_text_from_a_source_or_the_model_runs_no_command), FsFuzz.PaperText,
            s => Safe(s, PaperLatex.Escape(s), "The escaped text"), Cases);

    [Fact]
    public void Escaping_the_escaped_text_again_keeps_it_safe() =>
        FsFuzz.Check(nameof(Escaping_the_escaped_text_again_keeps_it_safe), FsFuzz.PaperText,
            s => Safe(s, PaperLatex.Escape(PaperLatex.Escape(s)), "Escaped twice, the text"), Cases);

    private static readonly System.Text.RegularExpressions.Regex Address = new(@"https?://\S+", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    [Fact]
    public void Every_address_comes_back_as_one_link() =>
        FsFuzz.Check(nameof(Every_address_comes_back_as_one_link), FsFuzz.PaperText, s =>
        {
            string escaped = PaperLatex.Escape(s);
            int addresses = Address.Matches(s).Count, links = escaped.Split(@"\url{").Length - 1;
            if (addresses != links) throw new InvalidOperationException($"{addresses} address(es) gave {links} link(s): {Fuzz.Escape(escaped)}");
        }, Cases);

    private static readonly Arbitrary<string> PlainWords = Arb.From(
        Gen.ArrayOf(Gen.Elements("review", "agent", "Data", "model", "2025", "x", "abc", "TraceableAI"))
           .Select(words => string.Join(" ", words)), FsFuzz.Shrink);

    [Fact]
    public void Plain_words_come_out_as_they_went_in() =>
        FsFuzz.Check(nameof(Plain_words_come_out_as_they_went_in), PlainWords, s =>
        {
            if (PaperLatex.Escape(s) != s) throw new InvalidOperationException($"changed to {Fuzz.Escape(PaperLatex.Escape(s))}");
        }, Cases);

    [Theory]
    [InlineData(@"\input{x}", "runs the command")]
    [InlineData("a^^5cb", "^^")]
    [InlineData("50%", "unescaped")]
    [InlineData("{a", "unclosed brace")]
    [InlineData("$x$", "maths holding more")]
    [InlineData("$^{4}^{5}$", "double superscript")]
    [InlineData(@"\url{a\b}", "backslash inside")]
    [InlineData(@"\cite{x}", "reference key")]
    [InlineData("a~b", "unescaped")]
    [InlineData("$$", "display maths")]
    public void The_checker_finds_what_could_run(string latex, string expected) =>
        Assert.Contains(expected, LatexSafety.Problem(latex) ?? "(none)");

    [Fact]
    public void The_checker_accepts_what_the_escaper_writes()
    {
        string escaped = PaperLatex.Escape("A \\ { } $ & # ^ _ ~ % *venue* \"q\" 10^6 α et al. see [1, 2] https://a.org/x_y%z.");
        Assert.Null(LatexSafety.Problem(escaped));
        Assert.Contains(@"\cite{ref1,ref2}", escaped);
        Assert.Contains(@"\url{", escaped);
    }
}
