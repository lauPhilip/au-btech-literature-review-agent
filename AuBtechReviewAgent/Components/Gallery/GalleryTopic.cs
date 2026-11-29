using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

/// <summary>
/// A gallery version's page as a topic page (issue #633): its title and h1 are the research question the review
/// answered, and above the report it shows the PRISMA counts, the themes in short and the verdict bar. All of it is
/// written in code from the version's copy (the ledger and the citation audit in its folder), never by a model at the
/// time the page is drawn. A theme's summary is the first sentence of the description the run's codebook gave it,
/// which the report already shows, cut at a word.
/// </summary>
public static class GalleryTopic
{
    /// <summary>The longest theme summary, in characters, before it is cut at a word.</summary>
    public const int SummaryLength = 200;

    /// <summary>One theme: its name, how many included studies it rests on, and its summary ("" when it has none).</summary>
    public sealed record ThemeLine(string Name, int Studies, string Summary);

    /// <summary>What the page shows above the report.</summary>
    /// <param name="Counts">The PRISMA counts in the order of the flow, each with its label.</param>
    /// <param name="Themes">The themes in the codebook's order.</param>
    /// <param name="Verdicts">The citation verdicts, as the report counts them.</param>
    public sealed record Summary(IReadOnlyList<(string Label, int Count)> Counts, IReadOnlyList<ThemeLine> Themes, VerdictTally Verdicts);

    /// <summary>The page's title and h1: the first research question, or the report's title when the run had none.</summary>
    public static string Heading(GalleryEntry e) =>
        e.Questions.Select(q => string.Join(' ', (q ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            .FirstOrDefault(q => q.Length > 0) ?? e.Title;

    /// <summary>
    /// The summary of one version, from its copied files. Without a readable ledger the counts are the entry's own and
    /// there are no themes; without an audit the verdicts are the ledger's figures (VerdictTally.ForRun).
    /// </summary>
    public static Summary Read(string versionFolder, GalleryEntry e)
    {
        var state = GallerySnapshot.LoadLedger(versionFolder);
        var s = state?.Stats;
        var counts = s == null
            ? new List<(string, int)> { ("Records found", e.Identified), ("Studies included", e.Included) }
            : new List<(string, int)>
            {
                ("Records found", s.TotalIdentified),
                ("Duplicates removed", s.DuplicatesRemoved),
                ("Records screened", s.Screened),
                ("Studies included", s.Included),
            };
        var themes = (state?.ThematicSynthesis?.Themes ?? new List<Theme>())
            .Where(t => !string.IsNullOrWhiteSpace(t.Name))
            .Select(t => new ThemeLine(Clean(t.Name), t.Studies.Distinct().Count(), FirstSentence(t.Description)))
            .ToList();
        return new Summary(counts, themes, VerdictTally.ForRun(versionFolder, s));
    }

    /// <summary>The first sentence of a description, on one line, cut at a word near <see cref="SummaryLength"/>.</summary>
    public static string FirstSentence(string? text)
    {
        string t = Clean(text);
        if (t.Length == 0) return "";
        int end = -1;
        for (int i = 0; i < t.Length - 1; i++)
        {
            if (t[i] is '.' or '!' or '?' && t[i + 1] == ' ' && i > 0 && !char.IsDigit(t[i - 1]))
            {
                end = i + 1;
                break;
            }
        }
        string first = end > 0 ? t[..end] : t;
        if (first.Length <= SummaryLength) return first;
        int cut = first.LastIndexOf(' ', SummaryLength - 1);
        return first[..(cut > SummaryLength / 2 ? cut : SummaryLength - 1)].TrimEnd(',', ';', ':') + "…";
    }

    private static string Clean(string? text) =>
        string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
