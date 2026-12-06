using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The search-adequacy guard. A run that took fewer than MinRecordsPerSource records per source, or identified fewer
// than MinRecordsIdentified records, is a pilot search: it cannot claim to have found the literature. The limitations
// and the abstract facts say so in code, counted from the ledger, and the title and the kicker on the front page call
// it a pilot systematic search rather than a systematic literature review, in the title's own case; any other title is
// kept. The limitations paragraph already names the cap (MethodsSectionWriter), so the pilot sentence names it in other
// words, and a "pilot" the model already wrote before the claim is taken in, so it is not said twice.
public static class SearchAdequacy
{
    public const int MinRecordsPerSource = 50;

    public const int MinRecordsIdentified = 100;

    public const string PilotKind = "Pilot systematic search";

    public static bool IsPilot(ReviewState? state) =>
        state != null && ((state.MaxResultsPerSource > 0 && state.MaxResultsPerSource < MinRecordsPerSource)
                          || state.Stats.TotalIdentified < MinRecordsIdentified);

    public static string Reason(ReviewState? state) => ReasonText(state, false);

    private static string ReasonText(ReviewState? state, bool capAlreadySaid)
    {
        if (!IsPilot(state)) return "";
        var s = state!;
        var parts = new System.Collections.Generic.List<string>();
        if (s.MaxResultsPerSource > 0 && s.MaxResultsPerSource < MinRecordsPerSource)
            parts.Add(capAlreadySaid
                ? $"was capped below the {MinRecordsPerSource} records per source that a full search needs"
                : $"took at most {s.MaxResultsPerSource} record{(s.MaxResultsPerSource == 1 ? "" : "s")} per source");
        if (s.Stats.TotalIdentified < MinRecordsIdentified)
            parts.Add($"identified {s.Stats.TotalIdentified} record{(s.Stats.TotalIdentified == 1 ? "" : "s")}");
        return string.Join(" and ", parts);
    }

    public static string LimitationSentence(ReviewState? state) => IsPilot(state)
        ? $"This was a pilot run, not a comprehensive search: the search {ReasonText(state, true)}, so relevant studies are likely to be missing and the findings show what a small sample of the literature says, not the state of the field. "
        : "";

    public static string AbstractFact(ReviewState? state) => IsPilot(state)
        ? $"Search scope: this was a pilot run, not a comprehensive search (the search {Reason(state)}). The abstract must say that it reports a pilot search, not a comprehensive one, and must not call the review comprehensive or systematic without the word pilot."
        : "";

    private static readonly Regex ReviewClaim = new(@"\b(?:(?:an?\s+)?pilot\s+|an?\s+)?systematic\s+(?:literature\s+|mapping\s+)?review\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string Title(string title, ReviewState? state)
    {
        if (!IsPilot(state) || string.IsNullOrWhiteSpace(title)) return title;
        return ReviewClaim.Replace(title, m =>
        {
            bool article = Regex.IsMatch(m.Value, @"^an?\s", RegexOptions.IgnoreCase);
            bool titleCase = Regex.IsMatch(m.Value, @"\bSystematic\b");
            string phrase = titleCase ? "Pilot Systematic Search" : "pilot systematic search";
            if (!article) return phrase;
            return (char.IsUpper(m.Value[0]) ? "A " : "a ") + phrase;
        });
    }

    public static string Kind(ReviewState? state) => IsPilot(state) ? PilotKind : "Systematic review";
}
