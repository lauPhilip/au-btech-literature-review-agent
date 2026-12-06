using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A DOI reduced to its bare "10.x/y" form, lower case and without a doi.org or doi: prefix, so duplicates are found
// and references matched; anything that is not a DOI gives null.
public partial class PrismaReviewEngine
{
    public static string? NormalizeDoi(string? doi)
    {
        if (string.IsNullOrWhiteSpace(doi)) return null;
        string d = Regex.Replace(doi.Trim(), @"^(https?://(dx\.)?doi\.org/|doi:)", "", RegexOptions.IgnoreCase).ToLowerInvariant();
        return Regex.IsMatch(d, @"^10\.\d{4,9}/\S+$") ? d : null;
    }
}
