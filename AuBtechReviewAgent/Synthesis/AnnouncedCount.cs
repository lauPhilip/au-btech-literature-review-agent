using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A sentence that announces a count in words and the items it counts (issue #949). In run 07eda61c the language edit
// split "three patterns may be dominant: A, B and C" into short sentences, and the abstract then read "three patterns
// may be dominant. A ... B ... C may also be dominant", which counts the third pattern twice. Code finds each
// announcement: a count in words, up to two modifiers, then a plural noun ("three patterns", "two dominant
// approaches"). It counts the items listed after a colon, a dash, "namely" or "such as" in the same sentence ("A, B and
// C", "A; B; and C", with citations and asides left out), or, when it lists none there, the sentences after it in the
// paragraph that open on "First", "Second" and so on. An edit is refused only when an announcement that listed as many
// items as it named before the edit lists fewer or more after it, so a text whose lists were never counted is left
// alone. In and SplitListProblem are public for unit tests.
public static class AnnouncedCount
{
    private static readonly string[] Words = { "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten" };

    private static readonly Regex Announcement = new(
        @"\b(?<count>two|three|four|five|six|seven|eight|nine|ten)\s+(?:(?!(?:of|the|a|an|and|or|to|in|for|on|with|by|from)\b)[\p{L}-]+\s+){0,2}?(?<noun>\p{L}[\p{L}-]*[\p{L}-[sSuU]]s)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Introducer = new(@":|\s[—–-]\s|—|\bnamely\b|\bsuch as\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Aside = new(@"\[[^\]]*\]|\([^)]*\)", RegexOptions.Compiled);
    private static readonly Regex Joiner = new(@"^(?:and|or)\s", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LastJoiner = new(@"\s(?:and|or)\s", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Ordinal = new(@"^\W*(?:first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth|finally|lastly)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public sealed record Found(string Sentence, string Phrase, string Key, int Count, int Listed);

    public static List<Found> In(string? text)
    {
        var found = new List<Found>();
        foreach (var paragraph in PlainEnglish.Paragraphs(text))
        {
            var sentences = PlainEnglish.Sentences(paragraph);
            for (int i = 0; i < sentences.Count; i++)
                foreach (Match m in Announcement.Matches(sentences[i]))
                {
                    int count = System.Array.IndexOf(Words, m.Groups["count"].Value.ToLowerInvariant()) + 2;
                    string rest = sentences[i][(m.Index + m.Length)..];
                    int listed = Introducer.Match(rest) is { Success: true } intro
                        ? ItemsIn(rest[(intro.Index + intro.Length)..])
                        : sentences.Skip(i + 1).Count(s => Ordinal.IsMatch(s));
                    string key = $"{m.Groups["count"].Value} {m.Groups["noun"].Value}".ToLowerInvariant();
                    found.Add(new Found(sentences[i], m.Value, key, count, listed));
                }
        }
        return found;
    }

    private static int ItemsIn(string list)
    {
        var pieces = Aside.Replace(list, " ").TrimEnd().TrimEnd('.', '!', '?').Split(list.Contains(';') ? ';' : ',')
            .Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (pieces.Count == 0) return 0;
        bool joined = pieces.Skip(1).Any(p => Joiner.IsMatch(p));
        return joined ? pieces.Count : pieces.Count + (LastJoiner.IsMatch(pieces[^1]) ? 1 : 0);
    }

    public static string? SplitListProblem(string original, string edit)
    {
        var kept = In(original).Where(f => f.Listed == f.Count).Select(f => f.Key).ToHashSet();
        if (kept.Count == 0) return null;
        var broken = In(edit).FirstOrDefault(f => f.Listed != f.Count && kept.Contains(f.Key));
        if (broken == null) return null;
        string listed = broken.Listed == 0 ? "lists none of them in that sentence" : $"lists {broken.Listed}";
        return $"Rewrite separated a count from the items it counts: \"{broken.Sentence}\" announces {broken.Phrase.ToLowerInvariant()} but {listed}, where the text before the edit listed all {broken.Count} with it.";
    }
}
