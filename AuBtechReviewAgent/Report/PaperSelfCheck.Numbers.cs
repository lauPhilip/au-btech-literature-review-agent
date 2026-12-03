using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

/// <summary>
/// Checks 1 and 5: the numbers of the abstract and the conclusion, and where the result figures appear. The editor's
/// review of run 50e9a8e3 found an abstract that called 433 sources "grey" when 433 counted both pools, and a figure from
/// one theme repeated in the answers, the discussion and the conclusion. Both are found here from the text alone.
/// </summary>
public static partial class PaperSelfCheck
{
    private static readonly Regex Number = new(@"(?<![\p{L}\d.,])(?<!\p{L}-)(?:" + ReviewWriter.DigitsPattern + ")", RegexOptions.Compiled);

    // A standard or a model named by letters and a number ("ISO 26262", "GPT-4.1", "GPT 4") is a name, not a figure. A decimal
    // after a space ("F1 0.9718", "R1 29.353 s") is a figure: only a hyphen joins a decimal to a name (issue #673).
    private static readonly Regex AcronymNumber = new(@"\b[A-Z][A-Z0-9]+(?:-\d+(?:[.,]\d+)?|\s\d+(?![.,]\d))\b", RegexOptions.Compiled);

    // Counts written in words, up to 999,999: hyphenated or spaced tens ("thirty-eight", "thirty eight") and "and" after a
    // hundred ("one hundred and five"). A number word joined to a word before it by a hyphen is part of that word, so the
    // "eight" of "thirty-eight" is never read on its own (issue #800). "One study found" is ordinary prose, not a count, so a
    // count in words is at least two.
    private static readonly string[] Units = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven",
        "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen" };
    private static readonly string[] Tens = { "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };
    private static readonly string UnitWord = "(?:" + string.Join("|", Units.Skip(1).OrderByDescending(u => u.Length)) + ")";
    private static readonly string Below100 = $@"(?:(?:{string.Join("|", Tens)})(?:[-\s]+(?:{string.Join("|", Units.Skip(1).Take(9))})\b)?|{UnitWord})";
    private static readonly string Below1000 = $@"(?:{UnitWord}\s+hundred(?:\s+(?:and\s+)?{Below100})?|{Below100})";
    private static readonly Regex WordCount = new(@"(?<![\p{L}\-])\b" + Below1000 + @"(?:\s+thousand(?:\s+(?:and\s+)?" + Below1000 + @")?)?\b" +
        @"(?=\s+(?:\p{L}+\s+)?(?:stud|record|paper|source|theme|code|duplicate|journal|conference|preprint|question|citation))", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The value of a count in words, as <see cref="WordCount"/> finds it: "one hundred and five" is 105.</summary>
    private static int WordValue(string words)
    {
        int total = 0, current = 0;
        foreach (string w in words.ToLowerInvariant().Split(new[] { ' ', '-', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (w == "hundred") current *= 100;
            else if (w == "thousand") { total += current * 1000; current = 0; }
            else if (Array.IndexOf(Units, w) is >= 0 and var u) current += u;
            else if (Array.IndexOf(Tens, w) is >= 0 and var t) current += (t + 2) * 10;
        }
        return total + current;
    }

    private static readonly Regex PercentAfter = new(@"^\s*(?:%|percent|per\s*cent|percentage|[.,]\d|x\b|×|-fold|fold\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ClauseStop = new(@"[,;:—–()]|\b(?:of|and|while|but|after|from|whereas|than|with)\b|\d", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Partitive = new(@"\d\s+(?:out\s+)?of\s+(?:the\s+|all\s+)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>A text without citation markers and without names that carry a number, so only figures and counts are left.</summary>
    internal static string Plain(string text) => AcronymNumber.Replace(Regex.Replace(text ?? "", @"\[[^\]]*\]", ""), "");

    /// <summary>The numbers of a sentence, with where each is and whether it is a percentage or a fold: digits, and counts written as words. Public for unit tests.</summary>
    public static List<(string Value, int Index, int Length, bool Figure)> NumbersOf(string sentence)
    {
        var real = ReviewWriter.ResultFigures(sentence);
        var found = Number.Matches(sentence).Cast<Match>()
            .Select(m => (Value: ReviewWriter.NumberValue(m.Value), m.Index, m.Length))
            .Where(m => real.Contains(m.Value))
            .Select(m => (m.Value, m.Index, m.Length, Figure: m.Value.Contains('.') || m.Value.Contains(',') || PercentAfter.IsMatch(sentence[(m.Index + m.Length)..])))
            .ToList();
        found.AddRange(WordCount.Matches(sentence).Cast<Match>().Where(m => WordValue(m.Value) > 1)
            .Select(m => (WordValue(m.Value).ToString(CultureInfo.InvariantCulture), m.Index, m.Length, false)));
        return found.OrderBy(f => f.Index).ToList();
    }

    /// <summary>The words that name what a number counts: those after it in its clause, or else those before it.</summary>
    private static List<PaperFact> NamedFacts(string sentence, int index, int length, IReadOnlyList<PaperFact> facts)
    {
        string after = sentence[(index + length)..];
        var stop = ClauseStop.Match(after);
        after = stop.Success ? after[..stop.Index] : after;
        var named = Named(string.Join(' ', after.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(5)), facts);
        return named.Count > 0 ? named : NamedBefore(sentence, index, facts);
    }

    /// <summary>The facts the words before a number name, in its clause: "full text was read for" in "Full text was read for five included studies".</summary>
    private static List<PaperFact> NamedBefore(string sentence, int index, IReadOnlyList<PaperFact> facts)
    {
        string before = sentence[..index];
        int cut = Math.Max(before.LastIndexOfAny(",;:—–()".ToCharArray()), Regex.Match(before, @"\d(?=\D*$)").Index);
        before = cut > 0 ? before[(cut + 1)..] : before;
        return Named(string.Join(' ', before.Split(' ', StringSplitOptions.RemoveEmptyEntries).TakeLast(5)), facts);
    }

    private static List<PaperFact> Named(string window, IReadOnlyList<PaperFact> facts) =>
        facts.Where(f => f.Words.Any(w => Regex.IsMatch(window, @"\b(?:" + w + ")", RegexOptions.IgnoreCase))).ToList();

    /// <summary>Check 1: every number of the abstract and the conclusion is one of the run's counts or in the results, and is attached to the right count.</summary>
    internal static PaperCheck NumbersCheck(PaperCheckInput input)
    {
        var check = new PaperCheck
        {
            Id = "numbers",
            Title = "Numbers in the abstract and conclusion",
            Explanation = "Every number in the abstract and the conclusion should be one of the run's own counts or a figure from the results, " +
                "and a count should name the right thing: the number of studies included is not the number screened. Names with a number in them, years and citation markers are left out. " +
                "The records per source in the appendix must add up to the counts of the flow diagram.",
        };
        var known = new HashSet<string>(input.Facts.Select(f => f.Value.ToString()));
        known.UnionWith(ReviewWriter.NumbersIn(input.FactsText));
        known.UnionWith(ReviewWriter.NumbersIn(Plain(string.Join("\n", input.Of(PaperPartKind.Theme, PaperPartKind.Overview).Select(p => p.Text)))));
        known.Add(input.Questions.Count.ToString());
        int numbers = 0;
        foreach (var part in input.Of(PaperPartKind.Abstract, PaperPartKind.Conclusion))
            foreach (var sentence in CitationSupportChecker.SplitSentences(Plain(part.Text)))
                foreach (var (value, index, length, figure) in NumbersOf(sentence))
                {
                    numbers++;
                    if (!known.Contains(value))
                    {
                        check.Evidence.Add(new(part.Name, part.Field, Short(sentence), $"{value} is neither one of the run's counts nor a figure in the results."));
                        continue;
                    }
                    // "3 of the 4 included studies": the second number is the whole the first is part of, not what the noun counts.
                    if (figure || Partitive.IsMatch(sentence[..index])) continue;
                    var named = NamedFacts(sentence, index, length, input.Facts);
                    if (named.Count == 0 || named.Any(f => f.Value.ToString() == value)) continue;
                    // "Full text was read for five included studies": the words before the number name what it counts, and the
                    // words after it only which studies (issue #938). The number is right when it is the count named first.
                    if (NamedBefore(sentence, index, input.Facts).Any(f => f.Value.ToString() == value)) continue;
                    var actual = input.Facts.Where(f => f.Value.ToString() == value).Select(f => f.Label).ToList();
                    check.Evidence.Add(new(part.Name, part.Field, Short(sentence),
                        $"{value} is given as {named[0].Label}, but the run counts {named[0].Value} {named[0].Label}" +
                        (actual.Count > 0 ? $"; {value} is the number of {string.Join(" or ", actual)}." : ".")));
                }
        int mismatched = check.Evidence.Count;
        bool perSource = SourceCountsAgainstFlow(check, input);
        check.Outcome = check.Evidence.Count == 0 ? CheckOutcome.Pass : CheckOutcome.Fault;
        check.Summary = check.Evidence.Count == 0
            ? $"All {Plural(numbers, "number", "numbers")} match the run's counts or the results." + (perSource ? " The records per source add up to the flow diagram." : "")
            : mismatched > 0 ? $"{Plural(mismatched, "number does", "numbers do")} not match the run's counts or the results." + (check.Evidence.Count > mismatched ? " The records per source do not add up to the flow diagram." : "")
            : "The records per source do not add up to the flow diagram.";
        return check;
    }

    /// <summary>
    /// The records per source (the appendix table) added up against the run's counts that the flow diagram prints. Both are written
    /// in code from the ledger, so a difference is a fault a reader finds by adding a column, not a note. Returns whether the
    /// review has per-source counts to check.
    /// </summary>
    private static bool SourceCountsAgainstFlow(PaperCheck check, PaperCheckInput input)
    {
        if (input.SourceCounts is not { Count: > 0 } rows) return false;
        void Compare(string column, int sum, string label)
        {
            if (input.Facts.FirstOrDefault(f => f.Label == label) is { } fact && fact.Value != sum)
                check.Evidence.Add(new("Records per source", "searchStrategyItem", $"{column}: {sum} in the table", $"The sources add up to {sum} {label}, but the run counts {fact.Value}."));
        }
        Compare("Returned", rows.Sum(r => r.Returned), "records identified");
        Compare("Duplicates", rows.Sum(r => r.Duplicates), "duplicates removed");
        Compare("Outside years", rows.Sum(r => r.OutsideYears), "records outside the year range");
        Compare("Over cap", rows.Sum(r => r.OverCap), "records over the per-source cap");
        foreach (var r in rows.Where(r => r.WentOn < 0))
            check.Evidence.Add(new("Records per source", "searchStrategyItem", r.Source, $"{r.Source} has more records removed ({r.Removed}) than returned ({r.Returned})."));
        return true;
    }

    /// <summary>The first sentence of a text that uses <paramref name="figure"/> as a result figure.</summary>
    private static string SentenceWith(string text, string figure, string facts) =>
        CitationSupportChecker.SplitSentences(text).FirstOrDefault(s => ReviewWriter.ResultFigures(Plain(s), facts).Contains(figure)) ?? "";

    /// <summary>
    /// Check 5: a result figure appears in one theme, in the abstract and in one place after the results (one answer, the
    /// discussion, one closing part or the concept map), and never in a second theme or in the directions for future research or the
    /// conclusion (the figure guard's rule, issue #452; the second theme, issue #673). The guard sends an answer back twice
    /// and then keeps it; this says what was kept.
    /// </summary>
    internal static PaperCheck FiguresCheck(PaperCheckInput input)
    {
        var check = new PaperCheck
        {
            Id = "figures",
            Title = "Result figures not repeated",
            Explanation = "A figure from the results (a percentage, an effect size, a count a study reports) belongs in one theme, the abstract and at most one place after the results. " +
                "The concept map counts as a place after the results. A second theme does not repeat it. The directions for future research and the conclusion say what the results mean, so they repeat no figure.",
        };
        var themes = input.Of(PaperPartKind.Theme).ToList();
        var results = themes.Count > 0 ? themes : input.Of(PaperPartKind.Overview).ToList();
        string facts = string.Join(" ", input.Facts.Select(f => f.Value)) + "\n" + input.FactsText + $"\n{input.Questions.Count}";
        var figures = ReviewWriter.ResultFigures(Plain(string.Join("\n", results.Select(p => p.Text))), facts);
        var after = input.Of(PaperPartKind.Discussion, PaperPartKind.Answer, PaperPartKind.Limitations, PaperPartKind.Implications, PaperPartKind.ConceptMap).ToList();
        var none = input.Of(PaperPartKind.FutureResearch, PaperPartKind.Conclusion).ToList();
        var repeated = new HashSet<string>();
        static string Names(IReadOnlyList<string> names) => names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
        foreach (var figure in figures.OrderBy(f => f, StringComparer.Ordinal))
        {
            bool Has(PaperPart p) => ReviewWriter.ResultFigures(Plain(p.Text), facts).Contains(figure);
            var inThemes = themes.Where(Has).ToList();
            if (inThemes.Count > 1)
            {
                repeated.Add(figure);
                check.Evidence.Add(new(string.Join(", ", inThemes.Skip(1).Select(p => p.Name)), inThemes[1].Field, Short(SentenceWith(inThemes[1].Text, figure, facts)),
                    $"{figure} from the results is given in more than one theme: {Names(inThemes.Select(p => p.Name).ToList())}. A figure belongs in one theme."));
            }
            var used = after.Where(Has).ToList();
            var barred = none.Where(Has).ToList();
            var extra = used.Skip(1).Concat(barred).ToList();
            if (extra.Count == 0) continue;
            repeated.Add(figure);
            string where = Names(used.Concat(barred).Select(p => p.Name).ToList());
            check.Evidence.Add(new(string.Join(", ", extra.Select(p => p.Name)), extra[0].Field, Short(SentenceWith(extra[0].Text, figure, facts)),
                $"{figure} from the results appears again in: {where}." + (barred.Count > 0 ? $" {string.Join(" and ", barred.Select(p => p.Name))} should use none." : "")));
        }
        check.Outcome = check.Evidence.Count == 0 ? CheckOutcome.Pass : CheckOutcome.Fault;
        check.Summary = figures.Count == 0 ? "The results give no figures to repeat."
            : check.Evidence.Count == 0 ? $"None of the {Plural(figures.Count, "result figure", "result figures")} is repeated beyond its place."
            : $"{Plural(repeated.Count, "result figure is", "result figures are")} repeated where the rule does not allow it.";
        return check;
    }
}
