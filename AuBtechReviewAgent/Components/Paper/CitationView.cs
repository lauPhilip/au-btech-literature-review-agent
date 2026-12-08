using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// How a citation's verdict is shown on a paper page, the same for every kind of review: its label, its colour (the five
// verdicts, and grey when not checked), the id of its number on the page, and the citations that need a reader's
// attention (partly or not supported), in reading order. A citation number in running text takes only its verdict's
// text colour, so it reads as a quiet marker (ui-cite, issue #736); its verdict is also in its title and accessible name.
// The reading order is the introduction, the results overview, the theme sections in order, the artifact, the
// discussion and the closing sections as the paper shows them, with the answers to the research questions just before
// the conclusion, and anything else last. When the answers close the results instead (issue #1233), they come after the
// last theme and before the artifact.
public static class CitationView
{
    public static string VerdictLabel(string? verdict) => verdict switch
    {
        CitationSupportChecker.Supported => "Supported",
        CitationSupportChecker.Partial => "Partly supported",
        CitationSupportChecker.NotSupported => "Not supported",
        CitationSupportChecker.Unverifiable => "Could not be verified",
        CitationSupportChecker.InsufficientEvidence => "Not enough text to check (abstract only)",
        _ => "Not checked",
    };

    public static string VerdictText(string? verdict) => verdict switch
    {
        CitationSupportChecker.Supported => "text-green-700",
        CitationSupportChecker.Partial => "text-amber-700",
        CitationSupportChecker.NotSupported => "text-red-700",
        CitationSupportChecker.InsufficientEvidence => "text-sky-700",
        _ => "text-gray-500",
    };

    public static string Chip(string? verdict) => verdict switch
    {
        CitationSupportChecker.Supported => "border-supported-border bg-supported-fill text-supported",
        CitationSupportChecker.Partial => "border-partly-border bg-partly-fill text-partly",
        CitationSupportChecker.NotSupported => "border-not-supported-border bg-not-supported-fill text-not-supported",
        CitationSupportChecker.InsufficientEvidence => "border-abstract-only-border bg-abstract-only-fill text-abstract-only",
        CitationSupportChecker.Unverifiable => "border-unverifiable-border bg-unverifiable-fill text-unverifiable",
        _ => "border-line bg-soft text-muted",
    };

    public static string Marker(string? verdict) => verdict switch
    {
        CitationSupportChecker.Supported => "text-supported",
        CitationSupportChecker.Partial => "text-partly",
        CitationSupportChecker.NotSupported => "text-not-supported",
        CitationSupportChecker.InsufficientEvidence => "text-abstract-only",
        CitationSupportChecker.Unverifiable => "text-unverifiable",
        _ => "text-muted",
    };

    public static string CiteId(string field, int sentence, int reference) => $"cite-{field}-{sentence}-{reference}";

    public static List<CitationSupportResult> Attention(IEnumerable<CitationSupportResult> checks, Func<string, int> rank) => checks
        .Where(c => c.Verdict is CitationSupportChecker.Partial or CitationSupportChecker.NotSupported)
        .OrderBy(c => rank(c.Field)).ThenBy(c => c.SentenceIndex).ThenBy(c => c.Reference).ToList();

    public static int FieldRank(string field, IReadOnlyList<string> themeFields, bool answersInResults = false)
    {
        if (field == "rationaleItem") return -1;
        if (field == "synthesisResultsItem") return 0;
        int section = themeFields.ToList().IndexOf(field);
        if (section >= 0) return 1 + section;
        if (field.StartsWith("artifact-", StringComparison.Ordinal)) return 1000;
        if (field.StartsWith("researchAnswer", StringComparison.Ordinal)
            && int.TryParse(field.AsSpan("researchAnswer".Length), out int rq)) return answersInResults ? 900 + rq : 2003 + rq;
        return field switch
        {
            "discussionItem" => 2000,
            "evidenceLimitationsItem" => 2001,
            "implicationsItem" => 2002,
            "futureResearchItem" => 2003,
            "conclusionItem" => 2100,
            _ => 3000,
        };
    }
}
