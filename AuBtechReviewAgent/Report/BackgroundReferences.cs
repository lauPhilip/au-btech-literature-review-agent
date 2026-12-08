using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The earlier reviews as background references (issue #1025). The reviews the search for earlier reviews kept
// (ReviewState.PriorReviews) are numbered after the included studies, in reference order, and only the rationale may cite
// them: they tell the reader what earlier reviews covered and when, and never stand for a finding of this review. One that
// is also an included study (same DOI or title) is left out, since it is cited as a study. The rationale's citations of
// them go through the citation check against their abstracts like any other. After the check only the ones the rationale
// still cites are kept, renumbered in order, and the rationale's markers and the check's records follow the new numbers,
// so the reference list holds no uncited work and no gap; a repair that moved one into another part loses it there. The methods give the search and the count in code.
public static class BackgroundReferences
{
    public const string Origin = "earlier review";
    private const string RationaleField = "rationaleItem";
    private static readonly Regex Marker = new(@"\s?\[(\d+(?:\s*[,–-]\s*\d+)*)\]", RegexOptions.Compiled);

    public static (List<IncludedPaperMetricRow> Rows, List<ReferencedPaper> Papers) Build(IReadOnlyList<PriorReview>? kept, IReadOnlyList<IncludedPaperMetricRow> included)
    {
        var dois = included.Select(r => Doi.Normalize(r.Doi)).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var titles = included.Select(r => TitleKey(r.Title)).ToHashSet(StringComparer.Ordinal);
        var built = new List<(IncludedPaperMetricRow Row, PriorReview Review)>();
        foreach (var review in kept ?? Array.Empty<PriorReview>())
        {
            string? doi = Doi.Normalize(review.Doi);
            if ((doi != null && !dois.Add(doi)) || !titles.Add(TitleKey(review.Title))) continue;
            var apa = ApaCitationBuilder.Build(new AcademicPaper(review.PaperId, review.Title, review.Abstract, $"Published: {review.Year}",
                review.Authors, review.Venue, review.Doi, review.Url));
            built.Add((new IncludedPaperMetricRow
            {
                PaperId = review.PaperId, Title = review.Title, ApaCitation = apa.Citation, Year = apa.Year, VenueType = apa.VenueType,
                VenueName = apa.VenueName, Authors = review.Authors.ToList(), Doi = review.Doi, Url = review.Url, Origin = Origin,
            }, review));
        }
        built = built.OrderBy(b => b.Row.ApaCitation, ApaCitationBuilder.ReferenceOrder).ThenBy(b => b.Row.PaperId, StringComparer.Ordinal).ToList();
        for (int i = 0; i < built.Count; i++) built[i].Row.ReferenceNumber = included.Count + i + 1;
        return (built.Select(b => b.Row).ToList(),
            built.Select(b => new ReferencedPaper(b.Row.ReferenceNumber, b.Row.PaperId, b.Row.Title, b.Review.Abstract, Array.Empty<DocumentChunk>())).ToList());
    }

    public static string PromptBlock(IReadOnlyList<IncludedPaperMetricRow> rows, IReadOnlyList<ReferencedPaper> papers)
    {
        if (rows.Count == 0) return "";
        var sb = new StringBuilder();
        sb.AppendLine().AppendLine();
        sb.AppendLine($"EARLIER REVIEWS (background references [{rows[0].ReferenceNumber}] to [{rows[^1].ReferenceNumber}]): reviews of the same subject found by a separate search; they are not included studies. " +
            "Cite them ONLY in the rationale, for what an earlier review covered and when, naming it as an earlier review (for example \"an earlier review [n] mapped ...\"), and only for what its abstract below says. " +
            "Never cite one for a finding of this review, and use them to show what is still missing: the gap this review fills.");
        foreach (var row in rows)
        {
            string text = papers.FirstOrDefault(p => p.ReferenceNumber == row.ReferenceNumber)?.Abstract ?? "";
            sb.AppendLine($"[{row.ReferenceNumber}] - {row.ApaCitation}");
            sb.AppendLine(PromptSafety.Wrap(text, $"abstract of reference {row.ReferenceNumber}"));
        }
        return sb.ToString().TrimEnd();
    }

    public static int CitableIn(string field, int includedCount, int backgroundCount) => field == RationaleField ? includedCount + backgroundCount : includedCount;

    public static List<IncludedPaperMetricRow> KeepCited(List<(string Field, string Text)> fields, IReadOnlyList<IncludedPaperMetricRow> rows, int includedCount,
        IEnumerable<CitationSupportResult>? checks = null)
    {
        if (rows.Count == 0) return new();
        int at = fields.FindIndex(f => f.Field == RationaleField);
        var cited = at < 0 ? new SortedSet<int>() : ThematicSynthesis.CitedIn(fields[at].Text);
        var kept = rows.Where(r => cited.Contains(r.ReferenceNumber)).ToList();
        var map = kept.Select((r, i) => (Old: r.ReferenceNumber, New: includedCount + i + 1)).ToDictionary(x => x.Old, x => x.New);
        for (int i = 0; i < fields.Count; i++)
            if (i == at) fields[i] = (RationaleField, Remap(fields[i].Text, map, includedCount));
            else if (ThematicSynthesis.CitedIn(fields[i].Text).Any(n => n > includedCount)) fields[i] = (fields[i].Field, Remap(fields[i].Text, new Dictionary<int, int>(), includedCount));
        foreach (var check in checks ?? Array.Empty<CitationSupportResult>())
            if (check.Field == RationaleField && map.TryGetValue(check.Reference, out int moved)) check.Reference = moved;
        foreach (var row in kept) row.ReferenceNumber = map[row.ReferenceNumber];
        return kept;
    }

    public static string Remap(string text, IReadOnlyDictionary<int, int> map, int includedCount) => Marker.Replace(text, m =>
    {
        var numbers = Expand(m.Groups[1].Value).Select(n => n <= includedCount ? n : map.TryGetValue(n, out int to) ? to : 0).Where(n => n > 0).Distinct().OrderBy(n => n).ToList();
        string lead = m.Value.StartsWith('[') ? "" : m.Value[..1];
        return numbers.Count == 0 ? "" : $"{lead}[{string.Join(", ", numbers)}]";
    });

    public static string? MethodsSentence(IReadOnlyList<PriorReview>? kept, IReadOnlyList<IncludedPaperMetricRow> cited)
    {
        if (kept == null) return null;
        string found = kept.Count switch
        {
            0 => "found none on the same subject",
            1 => "kept 1 on the same subject, judged from its title and abstract",
            _ => $"kept {kept.Count} on the same subject, judged from their titles and abstracts",
        };
        string citedText = kept.Count == 0 ? "" : cited.Count == 0 ? " The introduction cites none of them."
            : cited.Count == 1 ? $" The introduction cites 1 of them as background [{cited[0].ReferenceNumber}]."
            : $" The introduction cites {cited.Count} of them as background [{cited[0].ReferenceNumber}–{cited[^1].ReferenceNumber}].";
        return $"A separate search of OpenAlex for earlier reviews {found}.{citedText} Earlier reviews are not included studies and are not counted in the flow diagram.";
    }

    private static IEnumerable<int> Expand(string list)
    {
        foreach (var part in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var ends = part.Split(new[] { '–', '-' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToList();
            if (ends.Count == 2 && ends[1] >= ends[0] && ends[1] - ends[0] < 100) for (int n = ends[0]; n <= ends[1]; n++) yield return n;
            else foreach (int n in ends) yield return n;
        }
    }

    private static string TitleKey(string? title) => Regex.Replace((title ?? "").ToLowerInvariant(), @"[^a-z0-9]+", "");
}
