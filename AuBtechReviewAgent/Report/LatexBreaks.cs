using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Places where LaTeX may break a long word of escaped text, so a web address, a DOI or a commit hash ends at the margin
// instead of running past it (#505). TeX breaks a line only at a space or a hyphen, so an address of 80 characters with
// neither sticks out of the column, the table cell or the page; this is the cause of every overfull line in a real
// paper's reference list and appendix. Only words of 20 characters or more are touched: a break is allowed after "/",
// ".", "_", "=", "?", "&", "#" and ":" inside them when a letter, digit or escaped character follows (never before
// punctuation, so a line does not start with ")" or ";"), and every 6 characters of a run of letters and digits that
// holds a digit (a hash, an archive time stamp), never inside a command name. A break is \allowbreak{} and prints
// nothing: no hyphen is added to an address.
public static class LatexBreaks
{
    public const int LongWord = 20;

    public const string Break = @"\allowbreak{}";

    private static readonly Regex Code = new(@"(?<![\\A-Za-z0-9])(?=[A-Za-z]*[0-9])[A-Za-z0-9]{12,}", RegexOptions.Compiled);
    private static readonly Regex Separator = new(@"(\\[_&#]|[/.=?:])(?=[A-Za-z0-9\\])", RegexOptions.Compiled);

    public static string Allow(string escaped)
    {
        if (string.IsNullOrEmpty(escaped)) return escaped;
        return Regex.Replace(escaped, @"\S{" + LongWord + ",}", m => InWord(m.Value));
    }

    private static string InWord(string word)
    {
        string chunked = Code.Replace(word, m => Chunk(m.Value));
        return Separator.Replace(chunked, m => m.Value + Break);
    }

    private static string Chunk(string run)
    {
        var parts = new System.Collections.Generic.List<string>();
        for (int i = 0; i < run.Length; i += 6) parts.Add(run.Substring(i, System.Math.Min(6, run.Length - i)));
        return string.Join(Break, parts);
    }
}
