using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// How text from the run becomes LaTeX. Every piece of text from a source, the model or a user goes through Escape,
// Prose, Heading, Metadata or EscapeReference, so none of it can run a command: a backslash, a brace, "%", "#", "^" and
// "~" are written as characters, never as LaTeX, and characters pdflatex cannot set from UTF-8 (Cohen's kappa, a Greek
// letter in a source's name, #475, an emoji) are mapped by LatexText. Citation markers as CitationMarkers.Tidy writes
// them become \cite of the keys "ref1", "ref2", ..., which Build resolves; a marker Tidy could not read ("[5-3]",
// "[0]") stays as text instead of stopping the report. Prose writes one sentence per line, so a change in Overleaf or
// version control touches one line; a heading gets a plain form of its maths for the PDF's bookmarks. A reference keeps
// APA 7's closing full stop except after its DOI or address, where it would read as part of the link.
//
// The escaped text follows LaTeX's typography (#537): ``quotes'', an en dash in a range of numbers (a word with "/" or
// ":" is an address, a DOI or a time and keeps its hyphens; an ORCID iD keeps them as "-{}"), "et~al.\ " and a control
// space after an abbreviation, "\@." after an acronym that ends a sentence (a lone capital is an initial), and a tie
// before a citation written onto a word (#725). A number raised to a number is set as a power (#129), in ASCII digits
// only.
//
// A web address is set aside before escaping and comes back as \url{...}, with "\", braces and "^" as percent codes,
// since TeX reads "^^5c" as a backslash inside another command's argument (#813). Its placeholder is "@", letters and
// digits, with an "@" on each side of its number, and it grows until the text does not hold it, so text that looks like
// a placeholder stays text; it ends in "zz", so a full stop after an address still ends a sentence. Two maths spans
// side by side become one, and so do adjacent superscript or subscript digits, since "$$" or a double superscript stops
// pdflatex (all found by FsCheck, #813).
public static partial class PaperLatex
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    private static readonly Regex NumberRange = new(@"(?<![\w.\-])(\d{1,4})-(\d{1,4})(?![\w\-]|\.\d)", RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex Abbreviation = new(@"\b(e\.g|i\.e|cf|vs|approx)\. ", RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex Orcid = new(@"\b(\d{4})-(\d{4})-(\d{4})-(\d{3}[\dX])\b", RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex EtAl = new(@"\bet al\. ", RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex AcronymStop = new(@"(?<=[A-Za-z])([A-Z])\.(?=\s+[A-Z(`])", RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex LoneMark = new(@"(?<=\s)\?(?=\s|$)", RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex Marker = new(@"( ?)\[(\d{1,4}(?:(?:, |–)\d{1,4})*)\]", RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex SentenceEnd = new(@"(?<=[a-z0-9)\]}'][.!?](?:'')?) (?=[A-Z`\\])", RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex WebAddress = new(@"https?://[^\s]+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, Timeout);
    private static readonly Regex ElementStop = new(@"(?<=[\w}])\. (?=\\)", RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex MathSpan = new(@"(?<!\\)\$([^$]+)\$", RegexOptions.CultureInvariant, Timeout);

    public static string Escape(string input) => Escape(input, ' ');

    public static string Prose(string input) => Escape(input, ' ', prose: true);

    public static string Heading(string input)
    {
        string escaped = Typography(Markup(Clean(input ?? "", ' ')).Replace("*", ""));
        return MathSpan.Replace(escaped, m => @"\texorpdfstring{" + m.Value + "}{" + Plain(m.Groups[1].Value) + "}");
    }

    public static string Metadata(string input)
    {
        string escaped = Markup(Regex.Replace(Clean(input ?? "", ' '), @"\s+", " ").Replace("*", ""));
        return MathSpan.Replace(escaped, m => Plain(m.Groups[1].Value)).Replace("``", "\"").Replace("''", "\"");
    }

    public static string EscapeReference(string input)
    {
        string reference = Clean(input ?? "", ' ').TrimEnd(' ', ',');
        int lastSpace = reference.LastIndexOf(' ');
        if (reference.EndsWith('.') && reference[(lastSpace + 1)..].StartsWith("http", StringComparison.OrdinalIgnoreCase))
            reference = reference.TrimEnd('.');
        return Escape(reference, ' ', references: true);
    }

    private static string UrlText(string address) =>
        address.Replace(@"\", "%5C").Replace("{", "%7B").Replace("}", "%7D").Replace("^", "%5E").Replace("%", @"\%").Replace("#", @"\#");

    private static string AddressTag(string text)
    {
        if (!WebAddress.IsMatch(text)) return "";
        string mapped = LatexText.Map(text);
        for (int extra = 0; ; extra++)
        {
            string tag = "@url" + new string('x', extra);
            if (!text.Contains(tag, StringComparison.Ordinal) && !mapped.Contains(tag, StringComparison.Ordinal)) return tag;
        }
    }

    private static string HideAddresses(string text, List<string> addresses, string tag) => WebAddress.Replace(text, m =>
    {
        string address = m.Value.TrimEnd('.', ',', ';', ':', '"', '\'');
        if (address.EndsWith(')') && !address.Contains('(')) address = address[..^1];
        if (address.EndsWith(']') && !address.Contains('[')) address = address[..^1];
        addresses.Add(address);
        return $"{tag}{addresses.Count - 1}@zz" + m.Value[address.Length..];
    });

    private static string ShowAddresses(string escaped, List<string> addresses, string tag) => addresses.Count == 0 ? escaped
        : Regex.Replace(escaped, Regex.Escape(tag) + @"(\d+)@zz", m => @"\url{" + UrlText(addresses[int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)]) + "}");

    private static string Escape(string input, char trimEnd, bool references = false, bool prose = false)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var addresses = new List<string>();
        string cleaned = Clean(input, trimEnd), tag = AddressTag(cleaned);
        string hidden = HideAddresses(cleaned, addresses, tag);
        if (!references) hidden = CitationMarkers.Tidy(hidden);
        string escaped = Markup(hidden);
        escaped = Regex.Replace(escaped, @"\*([^*\n]+)\*", @"\textit{$1}");
        if (!references) escaped = Typography(escaped);
        escaped = LatexBreaks.Allow(escaped);
        if (!references) escaped = Marker.Replace(escaped, m => Cite(m, escaped));
        if (prose) return ShowAddresses(SentenceEnd.Replace(escaped, "\n"), addresses, tag);
        return ElementStop.Replace(ShowAddresses(escaped, addresses, tag), @".\ ");
    }

    private static string Clean(string input, char trimEnd) =>
        input.Replace("https://doi.org/XXXX-XXXXXX", "")
             .Replace("https://doi.org/XXXXXXX.XXXXXXX", "")
             .Replace("https://doi.org/XX.XXXX/", "")
             .Replace("https://doi.org/XXXX", "")
             .Replace("https://doi.org/XXX", "")
             .Replace("XXXXXX.XXXXX", "")
             .TrimEnd(trimEnd);

    private static string Markup(string text)
    {
        string escaped = text.Replace(@"\", @"\textbackslash ")
                             .Replace("&", @"\&")
                             .Replace("%", @"\%")
                             .Replace("$", @"\$")
                             .Replace("_", @"\_")
                             .Replace("#", @"\#")
                             .Replace("{", @"\{")
                             .Replace("}", @"\}")
                             .Replace("~", @"\textasciitilde ")
                             .Replace("^", @"\textasciicircum ");
        escaped = Regex.Replace(escaped, @"(?<![\w.])([0-9]+(?:\.[0-9]+)?)\\textasciicircum (-?[0-9]+)(?!\w)", m => $"${m.Groups[1].Value}^{{{m.Groups[2].Value}}}$");
        escaped = Regex.Replace(escaped, "\"([^\"\n]*)\"", "``$1''");
        escaped = LatexText.Map(CitationMarkers.MarksToLatex(escaped));
        escaped = escaped.Replace("...", @"\ldots{}");
        escaped = Regex.Replace(escaped, @"(?<!\\)\$\$", "");
        return Regex.Replace(escaped, @"(?<=([\^_])\{[^{}$]*)\}\1\{", "");
    }

    private static string Typography(string escaped)
    {
        escaped = Regex.Replace(escaped, @"\S+", m => m.Value.Contains('/') || m.Value.Contains(':') ? m.Value : NumberRange.Replace(m.Value, "$1--$2"));
        escaped = Orcid.Replace(escaped, "$1-{}$2-{}$3-{}$4");
        escaped = EtAl.Replace(escaped, @"et~al.\ ");
        escaped = Abbreviation.Replace(escaped, @"$1.\ ");
        escaped = AcronymStop.Replace(escaped, @"$1\@.");
        return LoneMark.Replace(escaped, "{?}");
    }

    private static string Cite(Match m, string text)
    {
        var parts = m.Groups[2].Value.Split(", ").Select(part => part.Split('–').Select(int.Parse).ToArray()).ToList();
        if (parts.Any(ends => ends.Any(n => n < 1) || ends.Length == 2 && ends[1] < ends[0])) return m.Value;
        var numbers = parts.SelectMany(ends => ends.Length == 2 ? Enumerable.Range(ends[0], ends[1] - ends[0] + 1) : ends);
        string cite = @"\cite{" + string.Join(",", numbers.Select(n => "ref" + n)) + "}";
        bool onWord = m.Index > 0 && char.IsLetterOrDigit(text[m.Index - 1]);
        return m.Groups[1].Length > 0 || onWord ? "~" + cite : "{" + cite + "}";
    }

    private static string Plain(string maths) => Regex.Replace(maths, @"\\([a-zA-Z]+)\s*", "$1 ").Replace("{", "").Replace("}", "").Replace("^", "").Replace("_", "").Trim();
}
