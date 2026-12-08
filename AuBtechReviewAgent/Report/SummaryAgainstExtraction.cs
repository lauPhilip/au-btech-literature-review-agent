using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// Table A.1's summary of a study is written at screening, from the abstract the source returned. When the study was
// later read in full text, the extraction (its verified method, sample and key findings, values and quotes) is the
// stronger evidence, and a result figure in the summary that the verified extracted values do not contain may come from
// another version of the paper (#809: "51.2% to 72.7% among five LLMs" against "49.06%-72.72% ... 7 LLMs"). Code leaves
// such a sentence out of the summary and writes the change in the row's SummaryNote. Only figures in digits count, as
// dropping every sentence with a number in words would empty Table A.1; when every sentence goes, a fixed text stands
// in. No model is asked.
//
// A study read from its abstract is checked the same way against the abstract it was screened on, with the verified
// extraction (#1182). A record with no abstract and no full text gets no summary at all: the screener could only write
// one from the title, and in the Kozak rerun 460d00ba it made up what the study focuses on, so Table A.1 says that no
// abstract was available (a source's placeholder abstract counts as none). Table A.1 shows a summary or says there is none; the reason is in SummaryNote, never in the
// table (#1204).
public static class SummaryAgainstExtraction
{
    public const string NothingLeft = "No summary; Table A.2 gives what was extracted.";

    public const string NoAbstract = "No abstract available.";

    public static int Apply(IEnumerable<IncludedPaperMetricRow> records, IEnumerable<StudyExtraction>? extractions,
        IReadOnlyDictionary<int, string>? abstracts = null)
    {
        var byReference = (extractions ?? Enumerable.Empty<StudyExtraction>()).GroupBy(e => e.ReferenceNumber).ToDictionary(g => g.Key, g => g.First());
        int changed = 0;
        foreach (var row in records)
            if (byReference.TryGetValue(row.ReferenceNumber, out var e) && Edit(row, e, abstracts?.GetValueOrDefault(row.ReferenceNumber))) changed++;
        return changed;
    }

    private static bool Edit(IncludedPaperMetricRow row, StudyExtraction e, string? abstractText)
    {
        if (e.Error != null || string.IsNullOrWhiteSpace(row.Summary) || row.Summary == NoAbstract) return false;
        bool noAbstract = abstractText != null && PlaceholderAbstract.Clean(abstractText).Trim().Length == 0;
        if (e.EvidenceBasis == StudyExtractor.NoText || (e.EvidenceBasis == "abstract only" && noAbstract))
        {
            row.SummaryNote = $"The record had no abstract and no full text, so the summary the screener wrote from its title is left out. The summary was: \"{row.Summary}\"";
            row.Summary = NoAbstract;
            return true;
        }
        string facts = e.EvidenceBasis switch
        {
            "full text" => Facts(e),
            "abstract only" when abstractText != null => PlaceholderAbstract.Clean(abstractText) + "\n" + Facts(e),
            _ => "",
        };
        if (facts.Trim().Length == 0) return false;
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
        string read = e.EvidenceBasis == "full text" ? "The full text was read, and its verified extraction does not contain" : "Neither the abstract nor the verified extraction contains";
        row.SummaryNote = $"The summary was written at screening, from the abstract. {read} {string.Join(", ", left.Distinct())}, so the sentences holding them were left out. The summary was: \"{was}\"";
        return true;
    }

    private static string Facts(StudyExtraction e) =>
        string.Join("\n", new[] { e.Method, e.Sample }.Concat(e.KeyFindings).Where(v => v is { QuoteVerified: true }).Select(v => v.Value + "\n" + v.Quote));

    private static List<string> Unknown(string sentence, string facts) =>
        ReviewWriter.ResultFigures(sentence, facts).OrderBy(n => n, StringComparer.Ordinal).ToList();
}
