namespace AuBtechReviewAgent;

// The reason an owner gives for cancelling a run, for every kind of review: kept as one line of plain text of at most
// MaxLength characters, and None when the owner gave no reason. The page and the API clean it the same way.
public static class RunCancelReason
{
    public const int MaxLength = 300;

    public const string None = "No reason was given.";

    public static string Clean(string? reason)
    {
        string clean = ReviewInputGuard.Normalize(reason, singleLine: true).Trim();
        if (clean.Length > MaxLength) clean = clean[..MaxLength].TrimEnd();
        return clean.Length == 0 ? None : clean;
    }
}
