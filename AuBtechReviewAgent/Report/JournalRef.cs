using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Reads an arXiv journal reference such as "Auton. Agents Multi Agent Syst. 38(1): 4 (2024)" into its name, volume,
// issue, pages or article number, and year (#566). arXiv gives it as one free string, which used to go into the
// reference whole, as an italic venue with the volume, issue, article number and year inside it. Only two common shapes
// are read: the full one ("Name 38(1): 4 (2024)", "Name 12, 100-110, 2023", "Name 7: e12 (2022)") and a name with a
// year in brackets, where only the bracketed year is taken off, so a conference named "AAMAS 2023" keeps its name.
// Anything else is left as it is.
public sealed record JournalRefParts(string Name, string? Volume, string? Issue, string? Pages, string? ArticleNumber, int Year);

public static class JournalRef
{
    private static readonly Regex Full = new(
        @"^(?<name>.*?\D)[,\s]+(?<vol>\d+)\s*(?:\((?<iss>[^()]{1,12})\))?\s*[:,]\s*(?:pp?\.\s*)?(?<loc>[A-Za-z]?\d+(?:\s*[-‐-—]+\s*[A-Za-z]?\d+)?)\s*(?:,\s*|\(\s*)(?<year>(?:19|20)\d{2})\s*\)?\.?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex NameAndYear = new(@"^(?<name>.*\S)\s*\((?<year>(?:19|20)\d{2})\)\.?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static JournalRefParts? Parse(string? venue)
    {
        string v = (venue ?? "").Trim();
        var m = Full.Match(v);
        if (m.Success)
        {
            string name = m.Groups["name"].Value.Trim().TrimEnd(',', ':').Trim();
            if (name.Length == 0) return null;
            string loc = m.Groups["loc"].Value;
            bool range = Regex.IsMatch(loc, @"\d\s*[-‐-—]");
            return new JournalRefParts(name, m.Groups["vol"].Value, m.Groups["iss"].Success ? m.Groups["iss"].Value.Trim() : null,
                range ? ReferenceDetails.PageRange(loc) : null, range ? null : loc, int.Parse(m.Groups["year"].Value));
        }
        var y = NameAndYear.Match(v);
        return y.Success ? new JournalRefParts(y.Groups["name"].Value.Trim().TrimEnd(','), null, null, null, null, int.Parse(y.Groups["year"].Value)) : null;
    }
}
