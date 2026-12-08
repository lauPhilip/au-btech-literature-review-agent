using System;
using System.Net;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Text from a source's metadata as a reader should see it (#1159). Titles, venues and names arrive with HTML entities
// ("Science &amp; Engineering", even "&amp;amp;") and with inline TeX in a title ("$\mathcal{B}$-coder"). Entities are
// decoded until none is left, and inline maths becomes plain text: a font command keeps its argument ("B-coder"),
// another command keeps its name ("$\alpha$" gives "alpha"), and braces, carets and underscores go. Only a span with
// a backslash, caret, underscore or brace is maths, so "$5 and $6" stays as it is. The same plain text
// then goes into the reference list, the appendix tables and the .bib file, so they cannot disagree.
public static partial class ApaCitationBuilder
{
    private static readonly Regex InlineMaths = new(@"\$([^$]{0,60}[\\^_{][^$]{0,60})\$", RegexOptions.Compiled);

    private static readonly Regex FontCommand = new(
        @"\\(?:mathcal|mathbf|mathrm|mathit|mathbb|mathsf|mathtt|mathfrak|boldsymbol|text|textbf|textit|textrm|emph)\s*\{([^{}]*)\}",
        RegexOptions.Compiled);

    public static string SourceText(string? text)
    {
        string s = text ?? "";
        for (int i = 0; i < 3 && s.Contains('&'); i++)
        {
            string decoded = WebUtility.HtmlDecode(s);
            if (decoded == s) break;
            s = decoded;
        }
        return InlineMaths.Replace(s, m =>
        {
            string inner = FontCommand.Replace(m.Groups[1].Value, f => f.Groups[1].Value);
            inner = Regex.Replace(inner, @"\\([A-Za-z]+)", "$1");
            return Regex.Replace(inner, @"[{}^_\\]", "");
        });
    }
}
