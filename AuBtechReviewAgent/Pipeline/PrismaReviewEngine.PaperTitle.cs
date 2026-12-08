using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A title reduced to lower-case words without punctuation, so duplicates are found across databases, near-duplicates
// compared word by word and seed papers matched, in every kind of review.
public partial class PrismaReviewEngine
{
    public static string NormalizeTitle(string? title) =>
        Regex.Replace(Regex.Replace((title ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}]+", " "), @"\s+", " ").Trim();
}
