using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The guard on result figures (issue #452). The audit of run cce1c6e4 found one figure from a theme ("34 %", "40-90 %")
// repeated in the discussion, the answers, the implications and the conclusion, so the review read as the same result
// over and over. A result figure may appear in its theme, in the abstract and in one place after the results (one
// answer, or the discussion, or one closing part); the directions for future research and the conclusion use none, as
// the rationale already does (#441). The guard is soft: a hard problem always sends an answer back, a figure problem at
// most FigureSendBacks times, then the answer is kept, and every send-back and every figure kept is written to the
// run's notes.
//
// The result figures of a text are its numbers in digits, without citation markers, years (1900 to 2099), the review's
// own counts and numbers that are part of a name. A comma before exactly three digits is a thousands separator, so the
// code's own counts, written without one, are the same number however the model writes them (issue #814). A number
// glued to a word ("GPT-4", "v2", "Llama3") is part of a name, and so is a whole number written with a space after a
// word that names a numbered thing, in lower case too ("Llama 3", "level 3", "Phase 2"), or after a capitalised word
// that is not a common opener of a count ("Across 12 studies", "In 40 cases"), unless a percent sign, a decimal or a
// fold follows; issue #452's guard misread such names. A number with a letter glued after it is no figure either ("mid-to-
// high 90s", "3D", "5G", "2.5D"), except a fold written "10x" (issue #1190: "90s" was read as the figure 90 and a theme was
// told to drop a finding it alone gave). Where a figure is held against a repeat, it is compared with its percent sign
// (FigureKeys): "14 kWh" and "14 percent" are two figures, not one given twice (issue #1184). The figure finders are
// public for unit tests.
public static partial class ReviewWriter
{
    public const int FigureSendBacks = 2;

    public const string DigitsPattern = @"\d{1,3}(?:,\d{3})+(?!\d)(?:\.\d+)?|\d+(?:[.,]\d+)?";

    private static readonly Regex Thousands = new(@"^\d{1,3}(?:,\d{3})+(?:\.\d+)?$", RegexOptions.Compiled);

    public static string NumberValue(string digits)
    {
        string value = digits.TrimEnd('.', ',');
        return Thousands.IsMatch(value) ? value.Replace(",", "", StringComparison.Ordinal) : value;
    }

    private static readonly Regex Figure = new(@"(?<![\p{L}\d.,])(?<!\p{L}-)(?:" + DigitsPattern + @")(?!\d|[.,]\d|[\p{L}-[xX×]])", RegexOptions.Compiled);

    public static HashSet<string> ResultFigures(string text, string facts = "") =>
        FiguresIn(text, facts).Select(f => f.Value).ToHashSet();

    public static HashSet<string> FigureKeys(string text, string facts = "") =>
        FiguresIn(text, facts).Select(f => f.Percent ? f.Value + "%" : f.Value).ToHashSet();

    private static readonly Regex PercentAfter = new(@"^\s*(?:[-–]\s*\d{1,3}(?:,\d{3})*(?:[.,]\d+)?\s*)?(?:%|percent\b|per\s*cent\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static IEnumerable<(string Value, bool Percent)> FiguresIn(string text, string facts)
    {
        var own = NumbersIn(facts ?? "");
        string plain = Regex.Replace(text ?? "", @"\[[^\]]*\]", "");
        return Figure.Matches(plain)
            .Where(m => !IsNameNumber(plain, m))
            .Select(m => (Digits: m.Value.TrimEnd('.', ','), Percent: PercentAfter.IsMatch(plain[(m.Index + m.Length)..])))
            .Where(n => !(n.Digits.Length == 4 && int.TryParse(n.Digits, out int y) && y >= 1900 && y <= 2099))
            .Select(n => (Value: NumberValue(n.Digits), n.Percent))
            .Where(n => !own.Contains(n.Value))
            .ToList();
    }

    private static readonly Regex WordBefore = new(@"(\p{L}[\p{L}\-]*)\s$", RegexOptions.Compiled);
    private static readonly Regex FigureAfter = new(@"^\s*(?:%|percent|per\s*cent|percentage|[.,]\d|x\b|×|-fold|fold\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly HashSet<string> NumberedNouns = new(StringComparer.OrdinalIgnoreCase)
        { "level", "phase", "version", "step", "stage", "tier", "type", "round", "wave", "generation", "table", "figure", "section", "chapter", "item", "rq", "gpt", "llama", "claude", "gemini", "mistral", "qwen", "python", "web" };

    private static readonly HashSet<string> CountOpeners = new(StringComparer.OrdinalIgnoreCase)
        { "a", "about", "across", "after", "all", "almost", "among", "approximately", "around", "at", "before", "between", "by", "each", "every", "for", "from", "here", "in", "just", "nearly", "of", "on", "only", "over", "roughly", "some", "the", "these", "those", "to", "under", "up", "with", "within", "both", "and", "or", "than", "while", "whereas", "but" };

    private static bool IsNameNumber(string text, Match number)
    {
        if (number.Value.Contains('.') || number.Value.Contains(',') || number.Value.Length > 3) return false;
        if (FigureAfter.IsMatch(text[(number.Index + number.Length)..])) return false;
        var before = WordBefore.Match(text[..number.Index]);
        if (!before.Success) return false;
        string word = before.Groups[1].Value;
        if (NumberedNouns.Contains(word)) return true;
        return char.IsUpper(word[0]) && !CountOpeners.Contains(word);
    }

    public static string? FigurePlacementProblem(string results, string facts, IReadOnlyList<(string Name, string Text)> parts,
        IEnumerable<string>? usedBefore = null, IReadOnlyCollection<string>? noFigures = null)
    {
        var figures = FigureKeys(results, facts);
        if (figures.Count == 0) return null;
        var placed = new Dictionary<string, string>();
        foreach (var (where, text) in (usedBefore ?? Array.Empty<string>()).Select(t => ("an earlier section", t)).Concat(parts.Select(p => (p.Name, p.Text))))
            foreach (var n in FigureKeys(text, facts).Where(figures.Contains).OrderBy(n => n, StringComparer.Ordinal))
            {
                if (noFigures?.Contains(where) == true)
                    return $"{where} uses {n}, a result figure; it says what the results mean, not the figures again, so leave {n} out.";
                if (placed.TryGetValue(n, out var first) && first != where)
                    return $"{where} uses {n}, a result figure {first} already gives; a figure appears in its theme and in one place after it, so leave it out here and say what it means instead.";
                placed.TryAdd(n, where);
            }
        return null;
    }

    public static TryValidator<T> WithFigureGuard<T>(Func<T, string?> hard, Func<T, string?> figures, string step, Action<string>? note) =>
        WithSoftGuard(hard, figures, step, "a repeated result figure", note, FigureSendBacks);
}
