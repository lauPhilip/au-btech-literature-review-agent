using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// How the in-text citations of main.tex are set: the numbers of one marker in ascending order, each number once, and a
// run of three or more consecutive numbers as a range ("[3, 5, 4, 4]" gives "[3–5]"), as numbered styles such as
// Vancouver do. Markers side by side, apart by spaces or a comma at most, become one marker ("[9][2][11]" gives "[2, 9,
// 11]", #725); a group that holds anything but reference numbers is left as it is. A list of three or more markers
// joined by commas and a last "and" ("[1], [4] and [27]") is one marker in the typeset paper too, so a list is never
// split into "[1, 4] and [27]" (#1167); "[2] and [5]" alone stays as written. A range written as two markers
// ("[1]–[3], [6] and [11]") becomes one range first, so it is never set as "[1]-[3, 6] and [11]" (#1167). Only the typeset paper changes: the
// run's files, the page's citation chips and the citation check keep one number per reference, so every number can
// still be traced to its verdict.
//
// It also marks, in code, each sentence whose citation the check could not confirm (a final verdict of not supported or
// could not be judged on at least one citation) with a dagger, and the first mark of a section carries the footnote.
// Sentences are split as the check split them (ReportEdits.SentenceSpans), and a sentence that no longer reads as the
// check read it is not marked. A run with nothing marked is written exactly as before. A mark is a private-use
// character (U+E000 or U+E001) placed before escaping and set as LaTeX by PaperLatex.Escape, and it counts only with
// Key behind it, a string drawn at random when the program starts and never written out, so a source or the model
// cannot forge one: a bare mark in their text is dropped (#818). Each mark's LaTeX starts with a brace, so LatexBreaks
// never puts a line break between a full stop and its dagger. The summary counts the marks set in the printed text, says
// in plain words what an unconfirmed citation is, and says that a citation of a silent abstract (insufficient evidence)
// is not marked, so the count matches the daggers a reader sees (#1146). Mark and CountMarks are public for unit tests.
public static class CitationMarkers
{
    public const string UnconfirmedNote = "The automated check could not confirm this citation.";

    internal const char Dagger = '\uE000', DaggerWithNote = '\uE001';
    private static readonly string Key = NewKey();
    private static readonly Regex AnyMark = new("[\uE000\uE001](" + Regex.Escape(Key) + ")?", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static string NewKey() => string.Concat(Enumerable.Range(0, 6).Select(_ => (char)('\uE100' + System.Security.Cryptography.RandomNumberGenerator.GetInt32(256))));

    public static string Mark(bool withNote) => (withNote ? DaggerWithNote : Dagger) + Key;

    public static int CountMarks(string text) => AnyMark.Matches(text).Count(m => m.Groups[1].Success);

    public const string DaggerLatex = @"{\textsuperscript{\dag}}";
    public const string DaggerWithNoteLatex = @"{\renewcommand{\thefootnote}{\dag}\footnote{" + UnconfirmedNote + "}}";

    public static bool IsUnconfirmed(string? verdict) =>
        verdict is CitationSupportChecker.NotSupported or CitationSupportChecker.Unverifiable;

    public static Dictionary<string, Dictionary<int, string>> Unconfirmed(IEnumerable<CitationSupportResult> checks) => checks
        .Where(c => IsUnconfirmed(c.Verdict))
        .GroupBy(c => c.Field, StringComparer.Ordinal)
        .ToDictionary(g => g.Key, g => g.GroupBy(c => c.SentenceIndex).ToDictionary(s => s.Key, s => s.First().Sentence), StringComparer.Ordinal);

    public static string MarkSentences(string text, IReadOnlyDictionary<int, string> sentences)
    {
        if (string.IsNullOrEmpty(text) || sentences.Count == 0) return text;
        var spans = ReportEdits.SentenceSpans(text);
        var result = new System.Text.StringBuilder(text.Length + sentences.Count);
        int from = 0;
        bool first = true;
        for (int i = 0; i < spans.Count; i++)
        {
            var (start, length) = spans[i];
            if (!sentences.TryGetValue(i, out string? read) || text.Substring(start, length).Trim() != read.Trim()) continue;
            result.Append(text, from, start + length - from).Append(Mark(first));
            from = start + length;
            first = false;
        }
        return result.Append(text, from, text.Length - from).ToString();
    }

    public static PrismaReport MarkUnconfirmed(PrismaReport report, IEnumerable<CitationSupportResult> checks)
    {
        var byField = Unconfirmed(checks);
        if (byField.Count == 0) return report;
        var copy = System.Text.Json.JsonSerializer.Deserialize<PrismaReport>(System.Text.Json.JsonSerializer.Serialize(report))!;
        int marked = 0;
        foreach (var (field, sentences) in byField)
        {
            if (ReportEdits.FieldText(copy, field) is not { } text) continue;
            string after = MarkSentences(text, sentences);
            marked += CountMarks(after);
            ReportEdits.SetField(copy, field, after);
        }
        if (marked == 0) return report;
        var all = checks.ToList();
        int silent = all.Count(c => c.Verdict == CitationSupportChecker.InsufficientEvidence && ReportEdits.FieldText(copy, c.Field) != null);
        copy.CitationCheckSummary = (copy.CitationCheckSummary + " " + MarkedSentence(marked) + " " + SilentAbstractSentence(silent)).Trim();
        return copy;
    }

    public static string SilentAbstractSentence(int count) => count switch
    {
        0 => "",
        1 => "One citation of a study read from its abstract alone, where the abstract is silent on the claim (insufficient evidence), is not marked, since a silent abstract is no evidence against it.",
        _ => $"The {count} citations of studies read from their abstract alone, where the abstract is silent on the claim (insufficient evidence), are not marked, since a silent abstract is no evidence against them.",
    };

    public static string MarkedSentence(int count) => count switch
    {
        0 => "No sentence is marked with a dagger (†): the check confirmed the citation of every sentence it judged.",
        1 => "One sentence whose citation the check did not confirm (judged not supported, or left unjudged because no quote from the paper backed the verdict) is marked with a dagger (†) and a footnote.",
        _ => $"A dagger (†) and a footnote mark the {count} sentences whose citation the check did not confirm (judged not supported, or left unjudged because no quote from the paper backed the verdict).",
    };

    internal static string MarksToLatex(string escaped) =>
        escaped.IndexOfAny(new[] { Dagger, DaggerWithNote }) < 0 ? escaped
            : AnyMark.Replace(escaped, m => !m.Groups[1].Success ? "" : m.Value[0] == Dagger ? DaggerLatex : DaggerWithNoteLatex);

    private static readonly Regex Marker = new(@"\[(\d{1,4}(?:\s*(?:,|[-–])\s*\d{1,4})*)\]", RegexOptions.Compiled);

    private static readonly Regex Adjacent = new(@"\[\d[\d,\s\-–]*\](?:[ \t]*,?[ \t]*\[\d[\d,\s\-–]*\])+", RegexOptions.Compiled);

    private static readonly Regex AndList = new(@"\[\d[\d,\s\-–]*\](?:, \[\d[\d,\s\-–]*\])+,? and \[\d[\d,\s\-–]*\]", RegexOptions.Compiled);

    private static readonly Regex DashedPair = new(@"\[(\d{1,4})\][ \t]*[-–][ \t]*\[(\d{1,4})\]", RegexOptions.Compiled);

    public static string Tidy(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        text = DashedPair.Replace(text, pair => Numbers($"{pair.Groups[1].Value}-{pair.Groups[2].Value}") is { Count: > 1 } range
            ? $"[{range[0]}–{range[^1]}]" : pair.Value);
        text = AndList.Replace(text, list => Marker.Matches(list.Value) is var marks && marks.Count == list.Value.Count(c => c == '[')
            && marks.All(m => Numbers(m.Groups[1].Value) != null)
            ? Regex.Replace(list.Value, @",? and \[", ", [") : list.Value);
        return Marker.Replace(MergeAdjacent(text), m => Numbers(m.Groups[1].Value) is { } numbers ? $"[{Compress(numbers)}]" : m.Value);
    }

    public static string MergeAdjacent(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        return Adjacent.Replace(text, group =>
        {
            var parts = Marker.Matches(group.Value).Cast<Match>().ToList();
            var numbers = parts.Select(p => Numbers(p.Groups[1].Value)).ToList();
            if (numbers.Any(n => n == null) || !OnlyMarkers(group.Value, parts)) return group.Value;
            return $"[{string.Join(", ", numbers.SelectMany(n => n!).Distinct().OrderBy(n => n))}]";
        });
    }

    private static bool OnlyMarkers(string group, List<Match> parts) =>
        parts.Count >= 2 && parts[0].Index == 0 && parts[^1].Index + parts[^1].Length == group.Length &&
        parts.Zip(parts.Skip(1), (a, b) => group[(a.Index + a.Length)..b.Index]).All(gap => Regex.IsMatch(gap, @"^[ \t]*,?[ \t]*$"));

    private static List<int>? Numbers(string inside)
    {
        var numbers = new List<int>();
        foreach (string part in inside.Split(','))
        {
            var ends = part.Split(new[] { '-', '–' }).Select(p => int.Parse(p.Trim())).ToArray();
            if (ends.Any(n => n < 1)) return null;
            if (ends.Length == 1) numbers.Add(ends[0]);
            else if (ends.Length == 2 && ends[0] < ends[1] && ends[1] - ends[0] <= 100) numbers.AddRange(Enumerable.Range(ends[0], ends[1] - ends[0] + 1));
            else return null;
        }
        return numbers.Distinct().OrderBy(n => n).ToList();
    }

    private static string Compress(List<int> numbers)
    {
        var parts = new List<string>();
        for (int i = 0; i < numbers.Count;)
        {
            int j = i;
            while (j + 1 < numbers.Count && numbers[j + 1] == numbers[j] + 1) j++;
            if (j - i >= 2) parts.Add($"{numbers[i]}–{numbers[j]}");
            else for (int k = i; k <= j; k++) parts.Add(numbers[k].ToString());
            i = j + 1;
        }
        return string.Join(", ", parts);
    }
}
