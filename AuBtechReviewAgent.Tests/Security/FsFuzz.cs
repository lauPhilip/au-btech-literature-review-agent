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
public static class FsFuzz
{
    /// <summary>Raises the number of cases of every FsCheck property, for a longer search before a release.</summary>
    public const string MaxTestVariable = "FSCHECK_MAXTEST";

    /// <summary>
    /// Replays one failing run: "seed,gamma,size", as FsCheck prints them after "Replay directly at failing step with", or
    /// the seed pair and size of "Last step was invoked with" when the first case failed.
    /// </summary>
    public const string ReplayVariable = "FSCHECK_REPLAY";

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
    public static void Check(string name, Arbitrary<string> texts, Action<string> property, int cases)
    {
        var config = Config.QuickThrowOnFailure.WithMaxTest(MaxTest(cases)).WithName(name).WithQuietOnSuccess(true);
        if (Replay is var (seed, gamma, size)) config = config.WithReplay(seed, gamma, size);
        FsCheck.Check.One(config, Prop.ForAll(texts, (string s) =>
        {
            try { property(s); }
            catch (Exception e) { throw new InvalidOperationException($"{name} failed on {Fuzz.Escape(s)}: {e.GetType().Name}: {e.Message}", e); }
        }));
    }
}
