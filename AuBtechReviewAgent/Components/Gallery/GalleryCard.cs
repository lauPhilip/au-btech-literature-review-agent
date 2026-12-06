using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The lines a gallery card and an entry's page show, written in code from the entry's stored figures: the name of the
// card the review was started from ("Systematic Review"), the counts ("7 studies from 120 records · 2 themes · 30
// citations checked"), the provenance line with the tool's version, the run and the versions, the counts of each
// version, the citation support ("Citations 118 of 121 supported, 2 partly"; nothing for an entry added before the
// verdicts were recorded, whose card says only how many were checked), the self-check line, and "How this was made" in
// two plain sentences (the report's methods section has the full account). A version's address, /gallery/{entry}/v/{n},
// stays the same while newer versions are added.
//
// Issue #542: the sitemap lists the catalogue and each entry whose page can be opened, at its own address (its newest
// version) with the day it last changed. The entries are public, since their owners agreed to share them; older
// versions keep their addresses but are left out, so a search engine lists each review once. The description a shared
// link shows (meta description, Open Graph and Twitter) says what kind of report it is, then its first research
// question, cut at a word to about 200 characters; the page escapes it as text.
public static class GalleryCard
{
    public static string TypeLabel(string card) =>
        ReviewModules.ForCard(card).Cards.FirstOrDefault(c => c.Key.Equals(card, StringComparison.OrdinalIgnoreCase))?.Name ?? "Review";

    public static string Date(DateTime utc) => utc.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    public static string Counts(GalleryEntry e)
    {
        var parts = new System.Collections.Generic.List<string>
        {
            $"{e.Included} {(e.Included == 1 ? "study" : "studies")} from {e.Identified} {(e.Identified == 1 ? "record" : "records")}",
        };
        if (e.Themes > 0) parts.Add($"{e.Themes} {(e.Themes == 1 ? "theme" : "themes")}");
        parts.Add($"{e.CitationsChecked} {(e.CitationsChecked == 1 ? "citation" : "citations")} checked");
        return string.Join(" · ", parts);
    }

    public static IEnumerable<(string Path, string ChangeFrequency, string Priority, DateTime? Changed)> SitemapPages(GalleryStore store, ReviewModulesOptions modules)
    {
        if (!store.Enabled) yield break;
        var shown = store.List().Where(e => modules.Shows(e.Card) && e.Module == ReviewModules.Default.Key).ToList();
        yield return ("/gallery", "weekly", "0.6", shown.Count > 0 ? shown.Max(e => e.LastChangedUtc) : null);
        foreach (var e in shown) yield return ($"/gallery/{e.Id}", "monthly", "0.5", e.LastChangedUtc);
    }

    public static string ShareDescription(GalleryEntry e)
    {
        string text = $"An example {TypeLabel(e.Card).ToLowerInvariant()} made with TraceableAI, with every citation checked against its source.";
        if (e.Questions.FirstOrDefault(q => !string.IsNullOrWhiteSpace(q)) is string question)
            text += " " + string.Join(' ', question.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        const int max = 200;
        if (text.Length <= max) return text;
        int cut = text.LastIndexOf(' ', max - 1);
        return text[..(cut > 100 ? cut : max - 1)].TrimEnd(',', ';', ':', '.') + "…";
    }

    public static string Provenance(GalleryEntry e)
    {
        string line = $"TraceableAI {ToolVersion.Display(e.ToolVersion)} · run {e.ShortRunId} · added {Date(e.AddedUtc)}";
        return e.Versions.Count > 1 && e.UpdatedUtc is DateTime updated ? $"{line} · {e.Versions.Count} versions, newest {Date(updated)}" : line;
    }

    public static string VersionPath(string entryId, int number) => $"/gallery/{entryId}/v/{number}";

    public static string VersionCounts(GalleryVersion v)
    {
        string line = $"{v.Included} {(v.Included == 1 ? "study" : "studies")} from {v.Identified} · {v.Citations.Checked} {(v.Citations.Checked == 1 ? "citation" : "citations")} checked";
        return v.Citations.HasVerdicts ? $"{line}, {v.Citations.Percent(v.Citations.Supported)}% supported" : line;
    }

    public static string? CitationSupport(CitationShares c)
    {
        if (!c.HasVerdicts || c.Checked <= 0) return null;
        string line = $"Citations {c.Supported} of {c.Checked} supported";
        if (c.Partly > 0) line += $", {c.Partly} partly";
        if (c.NotSupported > 0) line += $", {c.NotSupported} not supported";
        return line;
    }

    public static string? SelfCheckLine(GallerySelfCheck? s) => s == null ? null : $"Self-check: {s.Summary}";

    public static string HowMade(GalleryEntry e) =>
        $"This {TypeLabel(e.Card).ToLowerInvariant()} was run with TraceableAI {ToolVersion.Display(e.ToolVersion)} and finished on {Date(e.CompletedUtc)}. " +
        $"It found {e.Identified} {(e.Identified == 1 ? "record" : "records")}, included {e.Included} after screening, and checked each of its " +
        $"{e.CitationsChecked} {(e.CitationsChecked == 1 ? "citation" : "citations")} against the source it cites; the methods section of the report describes every step, and the counts come from the run's own files.";
}
