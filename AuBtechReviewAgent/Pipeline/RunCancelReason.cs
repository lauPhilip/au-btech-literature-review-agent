namespace AuBtechReviewAgent;

// The reason an owner gives for cancelling a run, for every kind of review (the systematic and the multivocal run, from
// the page or the API): it is kept as one line of plain text, cut to at most 300 characters, and a fixed sentence
// stands in when the owner gave no reason. The page and the API clean it the same way, so the ledger, run.json and the
// API's answer to a cancel always hold the same text.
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
