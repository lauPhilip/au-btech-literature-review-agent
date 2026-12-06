using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// The counts of the answers in code split by pool (#459): a frequency question such as "how often in grey and in
// academic sources?" asks for the comparison the guidelines draw between the state of the practice and the state of the
// art, and each finding is already labelled grey or academic in code. A grey literature review has no split and its
// counts stay in one column. With a split, a value table has one count column per pool and one for both, each count
// with its share of its own pool ("12 (15%)"), a "not stated" row for each pool, and a note on what each share is of;
// the answer's words read "60 sources, 74% of the grey and 46% of the academic ones".
public static partial class MultivocalPaperParts
{
    public sealed record PoolSplit(int Grey, int Academic, IReadOnlySet<int> AcademicReferences)
    {
        public int GreyOf(IEnumerable<int> references) => references.Distinct().Count(r => !AcademicReferences.Contains(r));
        public int AcademicOf(IEnumerable<int> references) => references.Distinct().Count(AcademicReferences.Contains);
    }

    public static PoolSplit? Split(MultivocalReportInput input)
    {
        if (!input.Ledger.HasFormalPool) return null;
        var numbers = MultivocalReporter.SourceNumbers(input.Extraction);
        var extracted = input.Extraction.Sources.Where(x => x.Error == null && numbers.ContainsKey(x.Address)).ToList();
        return new PoolSplit(extracted.Count(x => !x.Formal), extracted.Count(x => x.Formal),
            extracted.Where(x => x.Formal).Select(x => numbers[x.Address]).ToHashSet());
    }

    public static string CountWithShare(int count, int pool) => $"{count.ToString(CultureInfo.InvariantCulture)} ({Percent(count, pool)})";

    private static string[] CountHeaders(PoolSplit? split) =>
        split == null ? new[] { "Value", "Sources", "Share", "Cited" } : new[] { "Value", "Grey", "Academic", "Both", "Cited" };

    private static IReadOnlyList<string> CountRow(string value, int sources, IReadOnlyList<int> references, int extracted, PoolSplit? split, string cited) =>
        split == null
            ? new[] { value, sources.ToString(CultureInfo.InvariantCulture), Percent(sources, extracted), cited }
            : new[] { value, CountWithShare(split.GreyOf(references), split.Grey), CountWithShare(split.AcademicOf(references), split.Academic), CountWithShare(sources, extracted), cited };

    private static IReadOnlyList<string> NotStatedRow(int sources, IReadOnlyList<int> stating, int extracted, PoolSplit split) =>
        new[] { "not stated", CountWithShare(split.Grey - split.GreyOf(stating), split.Grey), CountWithShare(split.Academic - split.AcademicOf(stating), split.Academic), CountWithShare(sources, extracted), "" };

    private static string SplitNote(PoolSplit split) =>
        $"Each share is of its own pool: {split.Grey} grey and {split.Academic} academic sources were extracted, {split.Grey + split.Academic} together.";

    private static string CountPhrase(int sources, IReadOnlyList<int> references, int extracted, PoolSplit? split) =>
        split == null ? $"{Sources(sources)}, {Percent(sources, extracted)}"
            : $"{split.GreyOf(references)} grey ({Percent(split.GreyOf(references), split.Grey)}) and {split.AcademicOf(references)} academic ({Percent(split.AcademicOf(references), split.Academic)})";
}
