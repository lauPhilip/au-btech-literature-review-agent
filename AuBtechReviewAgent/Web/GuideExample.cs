using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

/// <summary>
/// The last section of the guide on verifying AI citations: the three checks as they went for one review in the
/// gallery, written in code from the figures stored with it (issue #631). The review's title is never part of a
/// paragraph, so a title can never be read as a link; the page shows it as text inside its own link.
/// </summary>
public static class GuideExample
{
    /// <summary>
    /// The review to show: the most recently changed systematic review in the gallery whose verdicts were recorded, or
    /// null when there is none. A review whose card is switched off, and a multivocal one, stay out, as on /gallery.
    /// </summary>
    public static GalleryEntry? Pick(IEnumerable<GalleryEntry> shown, ReviewModulesOptions modules) =>
        shown.Where(e => modules.Shows(e.Card) && e.Module == ReviewModules.Default.Key && e.Citations.HasVerdicts && e.Citations.Checked > 0)
            .OrderByDescending(e => e.LastChangedUtc)
            .FirstOrDefault();

    public const string Empty =
        "The gallery has no example review with checked citations yet, so there is nothing to show here. When one is added, this section shows how the three checks went for it.";

    public const string Intro = "Here are the three checks as they went for one review in the gallery of example reports:";

    /// <summary>The checks for one review, as plain paragraphs with no link and none of the review's own text.</summary>
    public static IReadOnlyList<string> Paragraphs(GalleryEntry e)
    {
        var c = e.Citations;
        var verdicts = new List<string> { $"{Count(c.Supported, "was", "were")} supported" };
        if (c.Partly > 0) verdicts.Add($"{Count(c.Partly, "was", "were")} partly supported");
        if (c.NotSupported > 0) verdicts.Add($"{Count(c.NotSupported, "was", "were")} not supported");
        string judged = verdicts.Count == 1 ? verdicts[0] : string.Join(", ", verdicts.Take(verdicts.Count - 1)) + " and " + verdicts[^1];

        string found = $"It found {Plural(e.Identified, "record")} and included {Plural(e.Included, "study", "studies")} after screening.";
        if (e.References > 0)
            found += $" Its reference list has {Plural(e.References, "entry", "entries")}. Each one is a record that a database returned, so the model wrote none of them.";
        var list = new List<string> { found, $"The check read {Plural(c.Checked, "citation")} against the studies they cite. Of these, {judged}." };
        if (c.Unverifiable > 0)
            list.Add($"For {Plural(c.Unverifiable, "citation")}, the quote behind the verdict was not found in the text, so the verdict could not be confirmed.");
        list.Add("Open the report and select any citation to see its verdict and the quote it rests on.");
        return list;
    }

    private static string Plural(int n, string one, string? many = null) => $"{n} {(n == 1 ? one : many ?? one + "s")}";

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}
