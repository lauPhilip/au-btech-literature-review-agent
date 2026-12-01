using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

/// <summary>
/// Table A.1's summary of a study is written at screening, from the abstract the source returned. When the study was
/// later read in full text, the extraction is the stronger evidence, and a result figure in the summary that
/// the verified extracted values do not contain may come from another version of the paper (issue #809: "51.2% to 72.7%
/// among five LLMs" against "49.06%-72.72% ... 7 LLMs"). Code leaves such a sentence out of the summary and writes the
/// change in the row's note. No model is asked.
/// </summary>
public static class SummaryAgainstExtraction
{
    /// <summary>What Table A.1 shows when every sentence of the summary had to be left out.</summary>
    public const string NothingLeft = "The summary written at screening gave figures that the full text does not contain, so it is left out. Table A.2 gives what was extracted from the full text.";

    /// <summary>
    /// Edits the summaries of <paramref name="records"/> whose study was read in full text. Returns how many were changed.
    /// A record's <see cref="IncludedPaperMetricRow.SummaryNote"/> says what was left out and why.
    /// </summary>
    public static int Apply(IEnumerable<IncludedPaperMetricRow> records, IEnumerable<StudyExtraction>? extractions)
    {
        var byReference = (extractions ?? Enumerable.Empty<StudyExtraction>()).GroupBy(e => e.ReferenceNumber).ToDictionary(g => g.Key, g => g.First());
        int changed = 0;
        foreach (var row in records)
            if (byReference.TryGetValue(row.ReferenceNumber, out var e) && Edit(row, e)) changed++;
        return changed;
    }

    private static bool Edit(IncludedPaperMetricRow row, StudyExtraction e)
    {
        if (e.Error != null || e.EvidenceBasis != "full text" || string.IsNullOrWhiteSpace(row.Summary)) return false;
        string facts = Facts(e);
        if (facts.Length == 0) return false;
        var kept = new List<string>();
        var left = new List<string>();
        foreach (var sentence in CitationSupportChecker.SplitSentences(row.Summary))
        {
            var unknown = Unknown(sentence, facts);
            if (unknown.Count == 0) kept.Add(sentence);
            else left.AddRange(unknown);
        }
        if (left.Count == 0) return false;
        string was = row.Summary;
        row.Summary = kept.Count > 0 ? string.Join(" ", kept) : NothingLeft;
        row.SummaryNote = $"The summary was written at screening, from the abstract. The full text was read, and its verified extraction does not contain {string.Join(", ", left.Distinct())}, so the sentences holding them were left out. The summary was: \"{was}\"";
        return true;
    }

    // The verified values and quotes of the extraction: its method, its sample and its key findings.
    private static string Facts(StudyExtraction e) =>
        string.Join("\n", new[] { e.Method, e.Sample }.Concat(e.KeyFindings).Where(v => v is { QuoteVerified: true }).Select(v => v.Value + "\n" + v.Quote));

    // Only figures in digits count: a summary says "compares two frameworks" in ordinary prose, and dropping every such
    // sentence would empty Table A.1. The sentence of #809 also held the range "51.2% to 72.7%".
    private static List<string> Unknown(string sentence, string facts) =>
        ReviewWriter.ResultFigures(sentence, facts).OrderBy(n => n, StringComparer.Ordinal).ToList();
}
