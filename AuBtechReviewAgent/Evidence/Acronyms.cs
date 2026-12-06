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
public static class Acronyms
{
    private static readonly Regex ShortForm = new(@"\(([A-Z][A-Za-z0-9]{1,7})\)", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex Token = new(@"\b[A-Z][A-Za-z0-9]{1,7}\b", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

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
            if (LongForm(key, window) is { } longForm) found[key] = longForm;
        }
        return found;
    }

    public static string? LongForm(string shortForm, string before)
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
        int start = l + 1;
        string longForm = before[start..].Trim().TrimEnd(',', ';', ':');
        if (longForm.Length <= shortForm.Length || longForm.IndexOfAny(new[] { '(', ')', '.', ';', ':' }) >= 0) return null;
        if (longForm.Split(' ', '-').Length < 2) return null;
        return longForm;
    }

    public static (string Value, List<string> Expanded) Expand(string value, IReadOnlyDictionary<string, string> defined)
    {
        var expanded = new List<string>();
        if (string.IsNullOrEmpty(value) || defined.Count == 0) return (value, expanded);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var edits = new List<(int At, string Acronym, string LongForm)>();
        foreach (Match m in Token.Matches(value))
        {
            string key = Key(m.Value);
            if (!LooksLikeAcronym(m.Value) || !seen.Add(key) || !defined.TryGetValue(key, out var longForm)) continue;
            if (value.Contains(longForm, StringComparison.OrdinalIgnoreCase) || (m.Index > 0 && value[m.Index - 1] == '(')) continue;
            edits.Add((m.Index, m.Value, longForm));
            expanded.Add(key);
        }
        var result = new StringBuilder(value);
        foreach (var (at, acronym, longForm) in edits.OrderByDescending(e => e.At))
            result.Remove(at, acronym.Length).Insert(at, $"{longForm} ({acronym})");
        return (result.ToString(), expanded);
    }
}
