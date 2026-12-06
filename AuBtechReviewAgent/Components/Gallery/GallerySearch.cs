using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The gallery's search box, on the server: a report matches when every word typed is found in its title, research
// questions, keywords (theme names) or the name of its review type. Case, accents of form and punctuation are folded as
// in GalleryFingerprint, so "AI-tutors" finds "AI tutors". No model and no index: the gallery holds at most a few dozen
// entries. The query is trimmed and cut to MaxQueryLength, so a long address cannot make the page slow.
//
// The year and version filters (issue #542) narrow the list further, by the year the run finished and by the tool's
// release line ("0.7" for 0.7.0 and 0.7.1-alpha.0.3), and are plain query parameters too. A year or line from the
// address that is missing, implausible or malformed counts as any. The years and lines offered come from the entries
// shown, newest first, and the status line under the filters says in words how many reports match what was asked.
public static class GallerySearch
{
    public const int MaxQueryLength = 120;

    public static string? Clean(string? query)
    {
        string q = (query ?? "").Trim();
        if (q.Length == 0) return null;
        return q.Length <= MaxQueryLength ? q : q[..MaxQueryLength].TrimEnd();
    }

    public static bool Matches(GalleryEntry entry, string? query)
    {
        var words = GalleryFingerprint.Fold(Clean(query)).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return true;
        string text = " " + GalleryFingerprint.Fold(string.Join(" ", Fields(entry))) + " ";
        return words.All(w => text.Contains(w, StringComparison.Ordinal));
    }

    public static IEnumerable<GalleryEntry> Filter(IEnumerable<GalleryEntry> entries, string? query) =>
        entries.Where(e => Matches(e, query));

    private static readonly Regex LinePattern = new(@"^(\d+\.\d+)\.\d+", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex LineValue = new(@"^\d{1,3}\.\d{1,3}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static int YearOf(GalleryEntry entry) => entry.CompletedUtc.Year;

    public static string? LineOf(GalleryEntry entry) =>
        LinePattern.Match(ToolVersion.Number(entry.ToolVersion)) is { Success: true } m ? m.Groups[1].Value : null;

    public static int? CleanYear(string? year) =>
        int.TryParse(year, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int y) && y is >= 2000 and <= 2999 ? y : null;

    public static string? CleanLine(string? line) => line != null && LineValue.IsMatch(line) ? line : null;

    public static IEnumerable<GalleryEntry> Narrow(IEnumerable<GalleryEntry> entries, int? year, string? line) =>
        entries.Where(e => (year == null || YearOf(e) == year) && (line == null || LineOf(e) == line));

    public static IReadOnlyList<int> Years(IEnumerable<GalleryEntry> entries) =>
        entries.Select(YearOf).Distinct().OrderByDescending(y => y).ToList();

    public static IReadOnlyList<string> Lines(IEnumerable<GalleryEntry> entries) =>
        entries.Select(LineOf).OfType<string>().Distinct()
            .OrderByDescending(l => Version.TryParse(l, out var v) ? v : new Version(0, 0)).ToList();

    public static string ResultLine(int count, string? query, int? year, string? line)
    {
        var filters = new List<string>();
        if (year != null) filters.Add($"finished in {year}");
        if (line != null) filters.Add($"made with TraceableAI {line}");
        string subject = count == 0 ? "No report matches" : $"{count} {(count == 1 ? "report matches" : "reports match")}";
        string what = query != null
            ? $" \"{query}\"" + (filters.Count > 0 ? ", " + string.Join(", ", filters) : "")
            : ": " + string.Join(", ", filters);
        string next = count > 0 ? "" : query != null ? " Try fewer or other words." : " Choose another year or version.";
        return subject + what + "." + next;
    }

    private static IEnumerable<string> Fields(GalleryEntry e) =>
        new[] { e.Title, GalleryCard.TypeLabel(e.Card) }.Concat(e.Questions).Concat(e.Keywords);
}
