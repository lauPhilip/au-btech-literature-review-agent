using System;
using System.Collections.Generic;
using System.Linq;
using FsCheck;
using FsCheck.Fluent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// FsCheck properties of the number readers (issue #814): <see cref="ReviewWriter.NumbersIn"/>, which the writing steps use
/// to find numbers the model added, <see cref="ReviewWriter.ResultFigures"/>, which finds the figures of the results, and
/// <see cref="PaperSelfCheck.NumbersOf"/> with the self-check's numbers check. A number is drawn by <see cref="FsFuzz"/>
/// and written in digits and in words, as a count, a percentage, a decimal or a range with an en dash. Whatever the form,
/// it reads as its value, and a count the run knows is never reported under another value. NumbersIn and ResultFigures read
/// digits only, so a number in words gives them nothing rather than a wrong value. Each property runs 2,000 cases.
/// </summary>
public class NumberReaderFuzzTests
{
    private const int Cases = 2000;

    private static readonly string[] Percent = { "%", " %", " per cent", " percent" };

    private static readonly Arbitrary<(FsFuzz.Spelled A, FsFuzz.Spelled B, int Form)> Figures = Arb.From(
        FsFuzz.AnyNumber.Generator.SelectMany(a => FsFuzz.AnyNumber.Generator.SelectMany(b => Gen.Choose(0, 5).Select(form => (a, b, form)))),
        t => FsFuzz.ShrinkSpelled(t.a).Select(a => (a, t.b, t.form)).Concat(FsFuzz.ShrinkSpelled(t.b).Select(b => (t.a, b, t.form))));

    /// <summary>A sentence of the results with one figure, or two in a range, and the values a reader should find in it.</summary>
    private static (string Sentence, FsFuzz.Spelled[] Numbers) Sentence((FsFuzz.Spelled A, FsFuzz.Spelled B, int Form) t) => t.Form switch
    {
        0 => ($"The pooled estimate was {t.A.Digits} across settings.", new[] { t.A }),
        1 or 2 or 3 => ($"Adoption rose by {t.A.Digits}{Percent[t.Form]} in the trials.", new[] { t.A }),
        4 => ($"Accuracy ranged from {t.A.Digits}–{t.B.Digits}{Percent[0]} in the trials.", new[] { t.A, t.B }),
        _ => ($"Accuracy improved by {t.A.Digits}{Percent[2]} and by {t.B.Digits}{Percent[3]}.", new[] { t.A, t.B }),
    };

    // A year is four plain digits from 1900 to 2099; ResultFigures leaves years out, but "2,019" is a count.
    private static bool Year(FsFuzz.Spelled n) => n.Fraction.Length == 0 && !n.Separators && n.Whole is >= 1900 and <= 2099;

    private static string Show((FsFuzz.Spelled A, FsFuzz.Spelled B, int Form) t) => Fuzz.Escape(Sentence(t).Sentence);

    private static void Same(IEnumerable<string> expected, IEnumerable<string> actual, string what)
    {
        var e = expected.Distinct().OrderBy(v => v, StringComparer.Ordinal).ToList();
        var a = actual.OrderBy(v => v, StringComparer.Ordinal).ToList();
        if (!e.SequenceEqual(a)) throw new InvalidOperationException($"{what} read [{string.Join(", ", a)}], not [{string.Join(", ", e)}].");
    }

    [Fact]
    public void A_number_in_digits_reads_as_its_value_in_NumbersIn() =>
        FsFuzz.Check(nameof(A_number_in_digits_reads_as_its_value_in_NumbersIn), Figures, t =>
        {
            var (sentence, numbers) = Sentence(t);
            Same(numbers.Select(n => n.Value), ReviewWriter.NumbersIn(sentence), "NumbersIn");
        }, Cases, Show);

    [Fact]
    public void A_figure_in_digits_reads_as_its_value_unless_it_is_a_year_or_a_known_count() =>
        FsFuzz.Check(nameof(A_figure_in_digits_reads_as_its_value_unless_it_is_a_year_or_a_known_count), Figures, t =>
        {
            var (sentence, numbers) = Sentence(t);
            Same(numbers.Where(n => !Year(n)).Select(n => n.Value), ReviewWriter.ResultFigures(sentence), "ResultFigures");
            // The review's own counts are written in code, in plain digits; however the text writes one, it is not a result figure.
            string known = numbers[0].Value;
            Same(numbers.Where(n => !Year(n) && n.Value != known).Select(n => n.Value), ReviewWriter.ResultFigures(sentence, $"{known} studies were included."),
                "ResultFigures with the first value as a known count");
        }, Cases, Show);

    [Fact]
    public void A_number_in_words_gives_NumbersIn_and_ResultFigures_nothing() =>
        FsFuzz.Check(nameof(A_number_in_words_gives_NumbersIn_and_ResultFigures_nothing), FsFuzz.AnyNumber, n =>
        {
            string sentence = $"The pooled estimate was {n.Words} per cent, and {n.Words} records were found.";
            Same(Array.Empty<string>(), ReviewWriter.NumbersIn(sentence), "NumbersIn");
            Same(Array.Empty<string>(), ReviewWriter.ResultFigures(sentence), "ResultFigures");
        }, Cases, n => n.ToString());

    private static readonly Arbitrary<(FsFuzz.Spelled N, bool Words)> Counts = Arb.From(
        FsFuzz.WholeNumber.Generator.SelectMany(n => Gen.Elements(true, false).Select(w => (n, w))),
        t => (t.w ? new[] { (t.n, false) } : Array.Empty<(FsFuzz.Spelled, bool)>()).Concat(FsFuzz.ShrinkSpelled(t.n).Select(n => (n, t.w))));

    // Four plain digits from 1900 to 2099 are taken for a year and left out by design, as the numbers check says; "2,019" is a count.
    private static bool YearShaped((FsFuzz.Spelled N, bool Words) c) => !c.Words && Year(c.N);

    private static string Written((FsFuzz.Spelled N, bool Words) c) => c.Words ? c.N.Words : c.N.Digits;
    private static string Abstract((FsFuzz.Spelled N, bool Words) c) => $"A pilot search identified {Written(c)} records.";

    [Fact]
    public void A_count_in_digits_or_words_reads_as_its_value_in_the_self_check() =>
        FsFuzz.Check(nameof(A_count_in_digits_or_words_reads_as_its_value_in_the_self_check), Counts, c =>
        {
            if (YearShaped(c))
            {
                Same(Array.Empty<string>(), PaperSelfCheck.NumbersOf(Abstract(c)).Select(n => n.Value), "NumbersOf, on a count that looks like a year,");
                return;
            }
            Same(new[] { c.N.Value }, PaperSelfCheck.NumbersOf(Abstract(c)).Select(n => n.Value), "NumbersOf");
            if (PaperSelfCheck.NumbersOf(Abstract(c)).Single().Figure) throw new InvalidOperationException("The count was read as a figure.");
        }, Cases, c => Fuzz.Escape(Abstract(c)));

    private static PaperCheck NumbersCheck(string abstractText, params PaperFact[] facts) => PaperSelfCheck.Run(new PaperCheckInput
    {
        Parts = new() { new("abstractItem", "Abstract", PaperPartKind.Abstract, abstractText) },
        Facts = facts.ToList(),
    }).Checks.Single(c => c.Id == "numbers");

    [Fact]
    public void A_known_count_is_never_reported_under_another_value() =>
        FsFuzz.Check(nameof(A_known_count_is_never_reported_under_another_value), Counts, c =>
        {
            int n = c.N.Whole;
            if (YearShaped(c)) return;
            var right = NumbersCheck(Abstract(c), new PaperFact("records identified", n, "identif"));
            if (right.Outcome != CheckOutcome.Pass) throw new InvalidOperationException("The right count failed: " + string.Join(" ", right.Evidence.Select(e => e.Detail)));
            var wrong = NumbersCheck(Abstract(c), new PaperFact("records identified", n + 1, "identif"), new PaperFact("studies included", n, "includ"));
            var detail = Assert.Single(wrong.Evidence).Detail;
            if (!detail.StartsWith($"{n} is given as records identified, but the run counts {n + 1} records identified; {n} is the number of studies included", StringComparison.Ordinal))
                throw new InvalidOperationException("The wrong count was reported as: " + detail);
        }, Cases, c => Fuzz.Escape(Abstract(c)));
}
