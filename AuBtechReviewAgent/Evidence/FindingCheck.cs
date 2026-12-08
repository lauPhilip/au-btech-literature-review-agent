using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Checks that a key finding of a systematic extraction is a result of the study (issue #1196): its value is a sentence
// with a verb, not a bare noun phrase such as "NP-hard combinatorial optimization problems", and, when the full text
// was read, its quote is not taken from the introduction, background or related work, unless the abstract says it too.
// Those sections are found in code from the paper's headings (numbered, on a line of their own, or in capitals), read
// in page order: a section opened by Introduction, Background, Related work, Literature review, Prior work or
// Motivation lasts until the next heading of another kind (Method, Results, Evaluation and the like). The verb test is
// lenient on purpose: an auxiliary, a word ending in -ed, a common result verb or a word ending in -s with more
// words after it is enough, so a real finding is seldom sent back. A finding marked "contrary" (issue #1181) is a result against the study's main finding, or the condition
// under which its results differ; the same checks hold for it.
public static class FindingCheck
{
    public const string Contrary = "contrary";

    private static readonly Regex Verb = new(
        @"\b(?:is|are|was|were|be|been|has|have|had|does|did|can|could|will|would|may|might|must|should|\p{L}{2,}ed" +
        @"|(?:show|reduc|improv|achiev|outperform|increas|decreas|reach|yield|find|found|report|identif|enabl|lower|rais|cut" +
        @"|perform|detect|predict|exceed|lead|led|caus|requir|depend|vari|match|surpass|sav|need|tak|mak|giv|provid|produc" +
        @"|allow|help|support|lack|remain|fail|succeed|beat|cost|differ|rise|rose|fall|fell|drop|grow|grew|correlat|affect" +
        @"|influenc|mitigat|attain|obtain|generat|discover|demonstrat|indicat|suggest|reveal|confirm|exhibit|deliver|accelerat" +
        @"|boost|halv|doubl|enhanc|ensur|prevent|stop|limit|solv|scor|run|ran|work|hold|held|keep|kept|gain|los|miss|rank" +
        @"|learn|benefit|contribut|complet|convert|handl|compar|cover|captur|express|explain|account|vary|tend|appear|seem)\p{L}*)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string Names = @"Introduction|Related\s+Works?|Background|Literature\s+Review|Prior\s+Work|Motivation" +
        @"|Methods?|Methodology|Materials\s+and\s+Methods|Approach|Proposed|System|Experiments?|Experimental|Evaluation|Results?|Findings" +
        @"|Discussion|Case\s+Study|Implementation|Conclusions?|Problem|Preliminaries|Design|Framework|Analysis";

    private static readonly Regex Heading = new(
        $@"(?<![\p{{L}}\p{{N}}.])(?:\d{{1,2}}(?:\.\d{{1,2}})*|[IVX]{{1,4}})\.?\s+(?<name>{Names})\b|^[ \t]*(?<name>{Names})[ \t]*$" +
        $@"|(?<![\p{{L}}])(?-i:(?<name>INTRODUCTION|RELATED WORKS?|BACKGROUND|LITERATURE REVIEW|METHODS?|METHODOLOGY|RESULTS?|EVALUATION|EXPERIMENTS?|DISCUSSION|CONCLUSIONS?))(?![\p{{L}}])",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private static readonly Regex BackgroundName = new(@"^(?:Introduction|Related|Background|Literature|Prior|Motivation)", RegexOptions.IgnoreCase);

    private static readonly Regex PresentVerb = new(@"\b\p{L}{3,}s\s+(?:[\p{Ll}\p{N}])", RegexOptions.CultureInvariant);

    public static bool HasVerb(string value) => Verb.IsMatch(value) || PresentVerb.IsMatch(value);

    public static string BackgroundText(IEnumerable<DocumentChunk> chunks)
    {
        var background = new StringBuilder();
        bool inBackground = false;
        foreach (var chunk in chunks)
        {
            string text = chunk.Text ?? "";
            int start = 0;
            foreach (Match m in Heading.Matches(text))
            {
                string name = m.Groups["name"].Value;
                if (!char.IsUpper(name[0])) continue;
                if (inBackground) background.AppendLine(text[start..m.Index]);
                inBackground = BackgroundName.IsMatch(name);
                start = m.Index;
            }
            if (inBackground) background.AppendLine(text[start..]);
        }
        return background.ToString();
    }

    public static string? Problem(IReadOnlyList<EvidencedValue>? findings, CanonicalText? background, CanonicalText? summary)
    {
        var all = findings ?? Array.Empty<EvidencedValue>();
        for (int i = 0; i < all.Count; i++)
            if (ProblemOf(all[i], background, summary) is { } problem) return $"keyFindings[{i}] {problem}";
        return null;
    }

    public static string? ProblemOf(EvidencedValue finding, CanonicalText? background, CanonicalText? summary)
    {
        string value = (finding.Value ?? "").Trim(), quote = (finding.Quote ?? "").Trim();
        if (value.Length == 0 || value.Equals("not reported", StringComparison.OrdinalIgnoreCase)) return null;
        if (!HasVerb(value))
            return $"(\"{value}\") has no verb; a finding is a sentence that says what this study found, measured or showed.";
        if (background != null && quote.Length > 0 && CitationSupportChecker.QuoteOccursIn(quote, background)
            && !(summary != null && CitationSupportChecker.QuoteOccursIn(quote, summary)))
            return "quotes the introduction or related work, which is background, not a result of this study; give a result the study found or measured instead.";
        return null;
    }

    public static bool IsContrary(EvidencedValue finding) => string.Equals(finding.Kind?.Trim(), Contrary, StringComparison.OrdinalIgnoreCase);
}
