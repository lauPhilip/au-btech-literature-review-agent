namespace AuBtechReviewAgent;

// The reason an owner gives for cancelling a run, for every kind of review (the systematic and the multivocal run, from
// the page or the API): it is kept as one line of plain text, cut to at most 300 characters, and a fixed sentence
// stands in when the owner gave no reason. The page and the API clean it the same way, so the ledger, run.json and the
// API's answer to a cancel always hold the same text.
public partial class PrismaReviewEngine
{
    public const int MaxCancelReasonLength = 300;

    public const string NoCancelReason = "No reason was given.";

    public static string CleanCancelReason(string? reason)
    {
        string clean = ReviewInputGuard.Normalize(reason, singleLine: true).Trim();
        if (clean.Length > MaxCancelReasonLength) clean = clean[..MaxCancelReasonLength].TrimEnd();
        return clean.Length == 0 ? NoCancelReason : clean;
    }
}
