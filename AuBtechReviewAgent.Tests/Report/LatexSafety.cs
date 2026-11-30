using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Reads escaped LaTeX the way TeX would and says what in it could act as more than text (issue #813). Escaped text may
/// hold only the commands the escaper writes itself: the escapes of special characters, \textit, \cite of reference keys,
/// \url, \allowbreak, \ldots, the maths letters and symbols of <see cref="LatexText"/> and the dagger of an unconfirmed
/// citation. Anything else, an unescaped special character, "^^", unbalanced braces or maths, or a double superscript, is
/// a problem.
/// </summary>
public static class LatexSafety
{
    private static readonly HashSet<string> Words = new(new[] { "textbackslash", "textasciitilde", "textasciicircum", "textit", "allowbreak", "ldots" }
        .Concat(Enumerable.Range(0, 0x10000).Where(c => c is < 0xD800 or > 0xDFFF).SelectMany(c => Commands((char)c))));

    // The maths letters and symbols LatexText writes for one character.
    private static IEnumerable<string> Commands(char c) =>
        Regex.Matches(LatexText.Map(c.ToString()), @"\\([A-Za-z]+)").Select(m => m.Groups[1].Value);

    private static readonly Regex Url = new(@"\\url\{([^{}]*)\}");
    private static readonly Regex Cite = new(@"\\cite\{ref\d{1,4}(?:,ref\d{1,4})*\}");
    private static readonly Regex Tie = new(@"et~al\.|~(?=\\cite\{)");
    private static readonly Regex Maths = new(@"(?<!\\)\$([^$]*)\$");
    private static readonly Regex DoubleScript = new(@"\^\{[^{}]*\}\^|_\{[^{}]*\}_");

    /// <summary>The first thing in <paramref name="latex"/> that could act as more than text, or null when there is none.</summary>
    public static string? Problem(string latex)
    {
        if (latex.Contains("^^")) return "\"^^\" can name any character, a backslash included";
        // The dagger of an unconfirmed citation is written by code; a space keeps the maths on either side apart.
        string text = latex.Replace(CitationMarkers.DaggerWithNoteLatex, " ").Replace(CitationMarkers.DaggerLatex, " ");
        foreach (Match u in Url.Matches(text))
            if (Regex.IsMatch(u.Groups[1].Value, @"\\(?![%#])")) return $"a backslash inside \\url: {u.Value}";
        text = Url.Replace(text, " ");
        if (text.Contains(@"\url")) return "\\url without a closed argument";
        text = Tie.Replace(text, " ");
        text = Cite.Replace(text, " ");
        if (text.Contains(@"\cite")) return "\\cite of something that is not a reference key";
        foreach (Match m in Maths.Matches(text))
        {
            string inside = m.Groups[1].Value;
            if (!Regex.IsMatch(inside, @"^(?:\\[A-Za-z]+|[0-9.,\-^_{} ])*$")) return $"maths holding more than numbers and symbols: {m.Value}";
            if (DoubleScript.IsMatch(inside)) return $"a double superscript or subscript, which stops pdflatex: {m.Value}";
        }
        return Walk(text);
    }

    private static string? Walk(string text)
    {
        int depth = 0;
        bool maths = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            switch (c)
            {
                case '\\':
                    if (i + 1 == text.Length) return "a backslash at the end";
                    char next = text[i + 1];
                    if (char.IsAsciiLetter(next))
                    {
                        int end = i + 1;
                        while (end < text.Length && char.IsAsciiLetter(text[end])) end++;
                        string name = text[(i + 1)..end];
                        if (!Words.Contains(name)) return $"runs the command \\{name}";
                        i = end - 1;
                    }
                    else if ("&%$_#{}@ ".Contains(next)) i++;
                    else return $"the control symbol \\{next}";
                    break;
                case '$':
                    if (i + 1 < text.Length && text[i + 1] == '$') return "\"$$\" starts display maths";
                    maths = !maths;
                    break;
                case '{': depth++; break;
                case '}':
                    if (--depth < 0) return "a closing brace with no opening one";
                    break;
                case '^' or '_' when !maths: return $"an unescaped \"{c}\" outside maths";
                case '&' or '#' or '%' or '~': return $"an unescaped \"{c}\"";
            }
        }
        if (maths) return "maths that is never closed";
        return depth == 0 ? null : $"{depth} unclosed brace(s)";
    }
}
