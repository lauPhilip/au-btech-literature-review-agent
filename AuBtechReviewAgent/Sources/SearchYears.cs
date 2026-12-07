namespace AuBtechReviewAgent;

// The run's publication years as a source is given them, so each source can ask its database for those years only
// (issue #1114). Without it a source spends its cap on records the year check throws away after the search.
// Active is false when the reviewer set no range, and then a source's address is the same as before. Scope is the text
// a source adds to SearchScope, so the search cache never reuses an answer fetched under other years.
public readonly record struct SearchYears(int From, int To)
{
    public bool Active => From > 0 && To >= From;

    public string Scope => Active ? $"years:{From}-{To}" : "";
}
