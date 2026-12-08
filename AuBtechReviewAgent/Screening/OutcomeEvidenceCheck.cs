using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Whether a screener's quote for a part that asks for results or an evaluation shows one (#1297). The key-term check
// of #1189 asks a quote to repeat a word of its part, which is right for a subject such as "knowledge graph" but wrong
// for "report measurable outcomes or a documented evaluation" or "report experimental results": the quote that shows
// those is a result ("94.2% threat classification accuracy, 73% reduction in MTTR"), not the words "measurable" or
// "experimental". In the benchmark runs on ceb7323 that turned 88 of El-Attar's and 206 of Tasarsu's yes answers into
// unclear, and El-Attar fell from 38 included studies to 2. A part is about outcomes when it names one (FrameWords) and
// holds no other content word than a qualifier of evidence (Qualifiers); a part that also names a subject, such as
// "apply a knowledge graph to fault diagnosis and evaluate it", still goes through the key-term check. For an outcome
// part the quote must show evidence: a figure standing on its own (so "GPT-2" or "COVID-19" is not one), or a word
// of evaluation, measurement or comparison (EvidenceStems, compared on their start). In those three runs this kept 575
// of the screener's 592 yes quotes for such parts; the rest were plans, future work, designs or summaries of others.
public static partial class OutcomeEvidenceCheck
{
    public static bool IsOutcomePart(IReadOnlyCollection<string> partWords, IReadOnlySet<string> framingWords) =>
        partWords.Any(FrameWords.Contains)
        && partWords.All(w => framingWords.Contains(w) || Qualifiers.Contains(w));

    public static bool Shows(string? quote)
    {
        string text = quote ?? "";
        if (Figure().IsMatch(text)) return true;
        return Words().Matches(text.ToLowerInvariant()).Any(m => EvidenceStems.Any(s => m.Value.StartsWith(s, StringComparison.Ordinal)));
    }

    [GeneratedRegex(@"(?<![\p{L}\p{N}-])\d+(?:[.,]\d+)?(?![\p{L}-])")]
    private static partial Regex Figure();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Words();

    public static readonly HashSet<string> FrameWords = new(StringComparer.Ordinal)
    {
        "outcome", "outcomes", "result", "results", "evaluate", "evaluates", "evaluated", "evaluating", "evaluation", "evaluations",
        "measure", "measures", "measured", "measuring", "measurable", "measurement", "measurements", "experimental", "experiment",
        "experiments", "validation", "validated", "performance", "effectiveness", "efficacy",
    };

    public static readonly HashSet<string> Qualifiers = new(StringComparer.Ordinal)
    {
        "measurable", "experimental", "experiment", "experiments", "quantitative", "qualitative", "numerical", "statistical",
        "performance", "effectiveness", "efficacy", "validation", "validated", "validate", "test", "tests", "tested", "testing",
        "trial", "trials", "real", "world", "practical", "clear", "concrete", "explicit",
    };

    private static readonly string[] EvidenceStems =
    {
        "evalu", "experim", "result", "outperf", "achiev", "accura", "precis", "recall", "perform", "benchmark", "demonstrat",
        "test", "valid", "measur", "metric", "improv", "reduc", "increas", "decreas", "compar", "baseline", "effective",
        "efficien", "speed", "faster", "slower", "latenc", "error", "score", "signific", "simulat", "empiric", "trial",
        "assess", "auc", "rmse", "mae", "f1", "superior", "competitive", "case", "finding", "found", "lesson", "survey",
        "interview", "participant", "pilot", "verif",
    };
}
