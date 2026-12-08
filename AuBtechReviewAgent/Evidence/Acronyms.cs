using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The acronyms a paper defines in its own text, "hardware-in-the-loop (HIL)", and their use in the extracted findings
// (issue #984). In run 63e454a5 a finding kept "HIL-integrated agentic test pipelines" bare, and the theme writer read
// HIL as human-in-the-loop in a paper on automotive software validation. A short form is two to eight letters in
// parentheses with at least two capitals ("(HIL)", "(LLMs)"). Its long form is found the way Schwartz and Hearst (2003)
// find it: the letters of the short form are matched, from the last, against the words just before the parentheses, the
// first letter must start a word, and the long form holds no bracket or sentence end. Only the paper's own text is read,
// never the model's. A finding gets the long form at the first use of each acronym, unless the acronym is already in
// parentheses or the finding already holds its long form; the edits are made from the last back so positions still hold.
// Issue #1153: a long form is taken only from text with ordinary word spacing (enough words for the letters, no run-on
// word, no "?" ligature or "]" of an arXiv margin stamp), with the words whose initials spell it tried first; it is kept singular and made plural for a plural use ("CNNs");
// an acronym inside a compound ("KG-SR-LLM") is left alone, "a"/"an" before it agrees with the long form, a following
// word the long form ends with ("DML logic") is not repeated, and a shared seen-set expands it once per study.
public static class Acronyms
{
    private static readonly Regex ShortForm = new(@"\(([A-Z][A-Za-z0-9]{1,7})\)", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex Token = new(@"\b[A-Z][A-Za-z0-9]{1,7}\b", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex FollowingWord = new(@"\G\s+([A-Za-z]+)\b", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex Article = new(@"(?<![A-Za-z])([Aa]n?)\s+$", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private const int LongestWord = 24;

    private static string Key(string shortForm) => shortForm.Length > 2 && shortForm.EndsWith('s') ? shortForm[..^1] : shortForm;

    private static bool LooksLikeAcronym(string s) => Key(s).Count(char.IsUpper) >= 2;

    public static Dictionary<string, string> DefinedIn(string? text)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(text)) return found;
        foreach (Match m in ShortForm.Matches(text))
        {
            string shortForm = m.Groups[1].Value, key = Key(shortForm);
            if (!LooksLikeAcronym(shortForm) || found.ContainsKey(key)) continue;
            var words = Regex.Split(text[..m.Index].TrimEnd(), @"\s+");
            int take = Math.Min(key.Length + 5, key.Length * 2);
            string window = string.Join(" ", words.Skip(Math.Max(0, words.Length - take)));
            if (LongForm(key, window) is { } longForm) found[key] = shortForm == key ? longForm : WithLastWord(longForm, Singular);
        }
        return found;
    }

    public static string? LongForm(string shortForm, string before)
    {
        int? start = InitialsStart(shortForm, before) ?? SchwartzHearstStart(shortForm, before);
        if (start is not { } at) return null;
        string longForm = before[at..].Trim().TrimEnd(',', ';', ':');
        if (longForm.Length <= shortForm.Length || longForm.IndexOfAny(new[] { '(', ')', '.', ';', ':', '[', ']', '?', '\uFFFD' }) >= 0) return null;
        var words = longForm.Split(new[] { ' ', '-', '/' }, StringSplitOptions.RemoveEmptyEntries);
        int letters = shortForm.Count(char.IsLetter);
        if (words.Length < 2 || words.Length < (letters <= 3 ? letters : letters - 1) || words.Any(w => w.Length > LongestWord)) return null;
        return longForm;
    }

    private static int? InitialsStart(string shortForm, string before)
    {
        var letters = shortForm.Where(char.IsLetter).Select(char.ToLowerInvariant).ToArray();
        var words = Regex.Matches(before, @"[A-Za-z0-9]+", RegexOptions.None, TimeSpan.FromSeconds(1));
        if (words.Count < letters.Length) return null;
        var last = words.Skip(words.Count - letters.Length).ToList();
        return last.Select(w => char.ToLowerInvariant(w.Value[0])).SequenceEqual(letters) ? last[0].Index : null;
    }

    private static int? SchwartzHearstStart(string shortForm, string before)
    {
        int s = shortForm.Length - 1, l = before.Length - 1;
        while (s >= 0)
        {
            char c = char.ToLowerInvariant(shortForm[s]);
            if (!char.IsLetterOrDigit(c)) { s--; continue; }
            while (l >= 0 && (char.ToLowerInvariant(before[l]) != c || (s == 0 && l > 0 && char.IsLetterOrDigit(before[l - 1])))) l--;
            if (l < 0) return null;
            l--; s--;
        }
        return l + 1;
    }

    public static (string Value, List<string> Expanded) Expand(string value, IReadOnlyDictionary<string, string> defined, ISet<string>? seen = null)
    {
        var expanded = new List<string>();
        if (string.IsNullOrEmpty(value) || defined.Count == 0) return (value, expanded);
        seen ??= new HashSet<string>(StringComparer.Ordinal);
        var edits = new List<(int Start, int Length, string Text)>();
        foreach (Match m in Token.Matches(value))
        {
            string key = Key(m.Value);
            if (!LooksLikeAcronym(m.Value) || !defined.TryGetValue(key, out var longForm) || (m.Index > 0 && value[m.Index - 1] == '-')) continue;
            if (!seen.Add(key)) continue;
            if (value.Contains(longForm, StringComparison.OrdinalIgnoreCase) || (m.Index > 0 && value[m.Index - 1] == '(')) continue;
            edits.Add(Edit(value, m, m.Value == key ? longForm : WithLastWord(longForm, Plural)));
            expanded.Add(key);
        }
        var result = new StringBuilder(value);
        foreach (var (start, length, text) in edits.OrderByDescending(e => e.Start))
            result.Remove(start, length).Insert(start, text);
        return (result.ToString(), expanded);
    }

    private static (int Start, int Length, string Text) Edit(string value, Match token, string longForm)
    {
        int start = token.Index, end = token.Index + token.Length;
        string last = longForm.Split(' ', '-')[^1];
        var next = FollowingWord.Match(value, end);
        if (next.Success && Singular(next.Groups[1].Value).Equals(Singular(last), StringComparison.OrdinalIgnoreCase)) end = next.Index + next.Length;
        string text = $"{longForm} ({token.Value})";
        var article = Article.Match(value[..start]);
        if (article.Success)
        {
            string a = "aeiouAEIOU".Contains(longForm[0]) ? "an" : "a";
            text = $"{(char.IsUpper(article.Groups[1].Value[0]) ? "A" + a[1..] : a)} {text}";
            start = article.Index;
        }
        return (start, end - start, text);
    }

    private static string WithLastWord(string longForm, Func<string, string> change)
    {
        int at = longForm.LastIndexOfAny(new[] { ' ', '-' }) + 1;
        return longForm[..at] + change(longForm[at..]);
    }

    private static string Singular(string word)
    {
        if (word.EndsWith("ies", StringComparison.OrdinalIgnoreCase) && word.Length > 4) return word[..^3] + "y";
        if (new[] { "sses", "xes", "ches", "shes" }.Any(e => word.EndsWith(e, StringComparison.OrdinalIgnoreCase))) return word[..^2];
        if (word.Length > 3 && word.EndsWith('s') && !new[] { "ss", "is", "us" }.Any(e => word.EndsWith(e, StringComparison.OrdinalIgnoreCase))) return word[..^1];
        return word;
    }

    private static string Plural(string word)
    {
        if (Singular(word) != word || word.EndsWith('s')) return word;
        if (word.Length > 2 && word.EndsWith('y') && !"aeiou".Contains(word[^2])) return word[..^1] + "ies";
        if (new[] { "x", "ch", "sh" }.Any(e => word.EndsWith(e, StringComparison.OrdinalIgnoreCase))) return word + "es";
        return word + "s";
    }
}
