using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FsCheck;
using FsCheck.Fluent;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// FsCheck generators over the vectors of <see cref="Fuzz"/> (issue #813), and the one way the FsCheck properties are run.
/// A piece of text is drawn by <see cref="Fuzz"/>'s own piece function from a seed FsCheck picks, so the #623 properties
/// and the FsCheck ones share one set of dangerous characters. What FsCheck adds is shrinking: a failing text is cut down
/// to the shortest one that still fails, which is the string to paste into an ordinary test.
/// </summary>
public static partial class FsFuzz
{
    /// <summary>Raises the number of cases of every FsCheck property, for a longer search before a release.</summary>
    public const string MaxTestVariable = "FSCHECK_MAXTEST";

    /// <summary>
    /// Replays one failing run: "seed,gamma,size", as FsCheck prints them after "Replay directly at failing step with", or
    /// the seed pair and size of "Last step was invoked with" when the first case failed.
    /// </summary>
    public const string ReplayVariable = "FSCHECK_REPLAY";

    /// <summary>
    /// The cases a coverage test looks at: 3,000 of size 40, always from the same seed. A coverage test asks whether a
    /// generator can make each kind of case, so a new draw each run only makes it flaky: on 5 December one CI run drew
    /// no DELETE with the second run's edit key and failed, and the rerun passed. The properties still draw new cases.
    /// </summary>
    public static T[] CoverageSample<T>(Gen<T> generator) => generator.Sample(3000, new Rnd(984), 40);

    /// <summary>A piece from the pools of <see cref="Fuzz"/>: controls, invisible and tag characters, lone surrogates, markers, scripts.</summary>
    public static Gen<string> GuardPiece { get; } = Gen.Choose(0, int.MaxValue - 1).Select(seed => Fuzz.Piece(new Random(seed), plain: false));

    /// <summary>A plain piece from <see cref="Fuzz"/>: a word, a space, a full stop or a line break.</summary>
    public static Gen<string> PlainPiece { get; } = Gen.Choose(0, int.MaxValue - 1).Select(seed => Fuzz.Piece(new Random(seed), plain: true));

    // What LaTeX reads as a command or as structure, the TeX primitives an attacker would try, and the inputs the escaper
    // treats specially (powers, quotes, citation markers, addresses and the placeholder that stands in for them, typography).
    private static readonly string[] Latex =
    {
        "\\", "{", "}", "$", "&", "#", "^", "_", "~", "%", "^^", "^^5c", "^^M", "\\\\", "$$", "\\(", "\\)", "\\[", "\\]",
        "\\input{/etc/passwd}", "\\write18{ls}", "\\immediate", "\\def\\x{y}", "\\catcode`\\^=12", "\\csname", "\\endcsname",
        "\\begin{document}", "\\end{document}", "\\verb|x|", "\\url{javascript:alert(1)}", "\\cite{ref1}", "\\textit{",
        "*", "*a*", "\"", "\"quoted\"", "...", "10^6", "2^-3", "10^6^7", "x^2", "a_b", "[1]", "[1, 2]", "[2–4]", "[5–3]", "[0]",
        "[3-1]", "[1–500]", "[9][2]", "https://example.org/a_b%20{c}#x", "http://x.y/\\z}", "https://doi.org/10.1/a_b.",
        "zzurl0zz", "zzurl7zz", "@url0zz", "@url", "@ur\u1E370zz", "\uFFFE", "\uFFFF", "\uE000", "e.g. ", "i.e. ", "et al. ", "LLM. The", " ? ", "0000-0002-1825-0097", "2019-2025",
        "\u03B1", "\u03BA", "\u2074", "\u2075", "\u2076", "\u2081", "\u2082", "\u00D7", "\u2264", "\u2212", "\u00B2",
        "abcdefghijkl0123456789xyz", "averyveryverylongword/with.separators_and#hash",
    };

    /// <summary>A piece that LaTeX, or the escaper, treats as more than a character.</summary>
    public static Gen<string> LatexPiece { get; } = Gen.Elements(Latex);

    /// <summary>A text of up to <paramref name="maxPieces"/> pieces, mixed from the given pools by their weights.</summary>
    public static Gen<string> Text(int maxPieces, params (int Weight, Gen<string> Pool)[] pools)
    {
        var piece = Gen.Frequency(pools.Select(p => (p.Weight, p.Pool)).ToArray());
        return Gen.Sized(size => Gen.Choose(0, Math.Min(size, maxPieces)))
                  .SelectMany(n => Gen.ArrayOf(piece, n))
                  .Select(parts => string.Concat(parts));
    }

    /// <summary>Dangerous text for the paper: LaTeX pieces mixed with the pools of the input guards.</summary>
    public static Arbitrary<string> PaperText { get; } =
        Arb.From(Text(40, (4, LatexPiece), (2, GuardPiece), (3, PlainPiece)), Shrink);

    /// <summary>
    /// Smaller texts to try when a text fails: the empty text, the text with a half, a quarter and so on down to one
    /// character cut out, then each character outside a–z replaced by "a". Every candidate is shorter or plainer, so
    /// shrinking ends.
    /// </summary>
    public static IEnumerable<string> Shrink(string s)
    {
        if (string.IsNullOrEmpty(s)) yield break;
        yield return "";
        for (int len = s.Length / 2; len > 0; len /= 2)
            for (int i = 0; i + len <= s.Length; i += len)
                yield return s.Remove(i, len);
        for (int i = 0; i < s.Length; i++)
            if (s[i] is < 'a' or > 'z') yield return string.Concat(s.AsSpan(0, i), "a", s.AsSpan(i + 1));
    }

    /// <summary>The number of cases: <paramref name="cases"/>, or <see cref="MaxTestVariable"/> when it is set.</summary>
    public static int MaxTest(int cases) =>
        int.TryParse(Environment.GetEnvironmentVariable(MaxTestVariable), out int n) && n > 0 ? n : cases;

    /// <summary>The run to replay from <see cref="ReplayVariable"/> ("seed,gamma,size"), or null.</summary>
    public static (ulong Seed, ulong Gamma, int Size)? Replay
    {
        get
        {
            var parts = (Environment.GetEnvironmentVariable(ReplayVariable) ?? "").Trim('(', ')', ' ').Split(',', StringSplitOptions.TrimEntries);
            return parts.Length == 3 && ulong.TryParse(parts[0], CultureInfo.InvariantCulture, out var seed)
                && ulong.TryParse(parts[1], CultureInfo.InvariantCulture, out var gamma) && int.TryParse(parts[2], CultureInfo.InvariantCulture, out var size)
                ? (seed, gamma, size) : null;
        }
    }

    /// <summary>
    /// Checks <paramref name="property"/> on <paramref name="cases"/> texts and throws on the first failure, after
    /// shrinking. The message holds FsCheck's replay numbers and the shrunk text as C# escapes, ready for a regression test.
    /// </summary>
    public static void Check(string name, Arbitrary<string> texts, Action<string> property, int cases) =>
        Check(name, texts, property, cases, Fuzz.Escape);

    /// <summary>The same as the check on texts, for any input that <paramref name="show"/> can print for a regression test.</summary>
    public static void Check<T>(string name, Arbitrary<T> inputs, Action<T> property, int cases, Func<T, string> show)
    {
        var config = Config.QuickThrowOnFailure.WithMaxTest(MaxTest(cases)).WithName(name).WithQuietOnSuccess(true);
        if (Replay is var (seed, gamma, size)) config = config.WithReplay(seed, gamma, size);
        FsCheck.Check.One(config, Prop.ForAll(inputs, (T input) =>
        {
            try { property(input); }
            catch (Exception e) { throw new InvalidOperationException($"{name} failed on {show(input)}: {e.GetType().Name}: {e.Message}", e); }
        }));
    }

    /// <summary>
    /// One number written two ways (issue #814): in digits, with or without thousands separators, and in words, with
    /// hyphenated tens ("thirty-eight") or spaced ones ("thirty eight") and "and" after a hundred or a thousand ("one hundred
    /// and five"). A decimal is read out digit by digit after "point". <see cref="Value"/> is what a reader should give.
    /// </summary>
    public sealed record Spelled(int Whole, string Fraction, bool Separators, bool SpacedTens, bool Capital)
    {
        public string Value => Whole.ToString(CultureInfo.InvariantCulture) + (Fraction.Length > 0 ? "." + Fraction : "");
        public string Digits => (Separators ? Whole.ToString("N0", CultureInfo.InvariantCulture) : Whole.ToString(CultureInfo.InvariantCulture)) + (Fraction.Length > 0 ? "." + Fraction : "");
        public string Words => Cap(InWords(Whole, SpacedTens) + (Fraction.Length > 0 ? " point " + string.Join(" ", Fraction.Select(d => Units[d - '0'])) : ""));
        private string Cap(string s) => Capital ? char.ToUpperInvariant(s[0]) + s[1..] : s;
        public override string ToString() => $"{Fuzz.Escape(Digits)} / {Fuzz.Escape(Words)}";
    }

    private static readonly string[] Units = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven",
        "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen" };
    private static readonly string[] Tens = { "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };

    /// <summary>A whole number from 0 to 999,999 in British English words, the oracle the readers are checked against.</summary>
    public static string InWords(int n, bool spacedTens = false) => n switch
    {
        < 20 => Units[n],
        < 100 => Tens[n / 10] + (n % 10 > 0 ? (spacedTens ? " " : "-") + Units[n % 10] : ""),
        < 1000 => Units[n / 100] + " hundred" + (n % 100 > 0 ? " and " + InWords(n % 100, spacedTens) : ""),
        _ => InWords(n / 1000, spacedTens) + " thousand" + (n % 1000 == 0 ? "" : (n % 1000 < 100 ? " and " : " ") + InWords(n % 1000, spacedTens)),
    };

    /// <summary>A count from 2 up, most often below a hundred, where words are written out in a paper.</summary>
    public static Gen<int> Count { get; } = Gen.Frequency(
        (4, Gen.Choose(2, 20)), (4, Gen.Choose(21, 99)), (2, Gen.Choose(100, 999)), (1, Gen.Choose(1000, 999_999)));

    private static Gen<Spelled> SpelledOf(Gen<int> whole, Gen<string> fraction) =>
        whole.SelectMany(n => fraction.SelectMany(f => Gen.Elements(0, 1, 2, 3, 4, 5, 6, 7).Select(flags =>
            new Spelled(n, f, (flags & 1) != 0 && n >= 1000, (flags & 2) != 0 && (flags & 4) != 0, (flags & 4) == 0 && (flags & 1) != 0))));

    /// <summary>A whole count, written in digits and in words.</summary>
    public static Arbitrary<Spelled> WholeNumber { get; } = Arb.From(SpelledOf(Count, Gen.Constant("")), ShrinkSpelled);

    /// <summary>A whole count or a decimal with one or two places ("38.5", "0.25"), written in digits and in words.</summary>
    public static Arbitrary<Spelled> AnyNumber { get; } = Arb.From(Gen.Frequency(
        (2, SpelledOf(Count, Gen.Constant(""))),
        (1, SpelledOf(Gen.Choose(0, 999), Gen.Choose(1, 99).Select(f => f < 10 ? f.ToString(CultureInfo.InvariantCulture) : f.ToString("00", CultureInfo.InvariantCulture)))))
        , ShrinkSpelled);

    /// <summary>Smaller or plainer numbers to try: no decimals, no separators, hyphenated tens, lower case, then a smaller whole.</summary>
    public static IEnumerable<Spelled> ShrinkSpelled(Spelled s)
    {
        if (s.Fraction.Length > 0) yield return s with { Fraction = "" };
        if (s.Separators) yield return s with { Separators = false };
        if (s.SpacedTens) yield return s with { SpacedTens = false };
        if (s.Capital) yield return s with { Capital = false };
        int floor = s.Fraction.Length > 0 ? 0 : 2;
        foreach (int n in new[] { floor, s.Whole / 10, s.Whole / 2, s.Whole - 1 }.Distinct().Where(n => n >= floor && n < s.Whole))
            yield return s with { Whole = n, Separators = s.Separators && n >= 1000 };
    }
}
