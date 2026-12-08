using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Included studies that are themselves reviews (a systematic review, a meta-analysis, a scoping review, a literature
// survey) are secondary studies: they summarise other studies and add no new evidence of their own. In a real run a
// systematic review alone carried the answer to RQ1. The class is decided in code (AGENTS.md rule 1): from the paper's
// title, or a verified quote of its method when the model's study type also names a review design, so a primary study
// whose method mentions an earlier review is not counted. A review's method quote may name no design, so a verified
// sample or finding quote that names the "primary sources" or "primary studies" it reads also counts, again only with a
// review design in the study type ("primary sources" in history or law names documents). A study type that names a
// review design also counts on its own when the appraisal found the study not empirical, the two answers agreeing
// (#1172: three reviews the paper called reviews were missed). A study whose verified quote says its own proposal was
// evaluated ("the proposed framework is evaluated") is primary unless its title names a review. "Survey" alone also
// names a questionnaire study: a title such as "A survey of agent memory" is a literature survey, but a bare study type
// of "survey" is not. Table A.2 labels them, the methods name them, the article info and self-check 13 count the same
// set, and an answer that rests on them is marked. ExcludingCriterion finds the part of the protocol's
// exclusion criteria that leaves out secondary studies ("not primary research", "secondary studies", "reviews",
// "literature surveys", "meta-analyses"; a peer review is not one), so the self-check can fault an included one (#1138).
public static class SecondaryStudy
{
    private static readonly (Regex Pattern, string Kind)[] Kinds =
    {
        (new Regex(@"\bmeta[\s-]?analys[ie]s\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "meta-analysis"),
        (new Regex(@"\bumbrella review\b|\breview of (?:systematic )?reviews\b|\btertiary study\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "umbrella review"),
        (new Regex(@"\bscoping review\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "scoping review"),
        (new Regex(@"\bsystematic (?:literature |mapping )?(?:review|mapping|map)\b|\bmapping study\b|\brapid review\b|\bmultivocal (?:literature )?review\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "systematic review"),
        (new Regex(@"\b(?:literature|narrative|state[\s-]of[\s-]the[\s-]art|critical|integrative) review\b|\breview of (?:the )?literature\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "literature review"),
        (new Regex(@"\bliterature survey\b|\bsurvey of (?:the )?literature\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "survey"),
    };

    private static readonly Regex SurveyTitle = new(@"^\s*(?:an?\s+)?(?:\w+\s+){0,2}survey\s+(?:of|on)\b(?!.{0,40}\b(?:practitioners|respondents|participants|users|developers|employees|students|engineers|managers)\b)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? KindIn(string? text)
    {
        foreach (var (pattern, kind) in Kinds)
            if (pattern.IsMatch(text ?? "")) return kind;
        return null;
    }

    public static string? KindInTitle(string? title) => KindIn(title) ?? (SurveyTitle.IsMatch(title ?? "") ? "survey" : null);

    public static (string Kind, string Basis, string Text)? Classify(StudyExtraction e)
    {
        if (e.Error != null) return null;
        if (KindInTitle(e.Title) is { } fromTitle) return (fromTitle, "title", e.Title);
        if (KindIn(e.StudyType) is not { } typed || EvaluatesItsOwnProposal(e)) return null;
        if (e.Method is { QuoteVerified: true } method && KindIn(method.Quote) is { } fromQuote)
            return (fromQuote, "method quote", method.Quote);
        if (e.Sample is { QuoteVerified: true } sample && PrimaryStudies.IsMatch(sample.Quote)) return (KindIn(e.StudyType)!, "sample quote", sample.Quote);
        foreach (var finding in e.KeyFindings)
            if (finding.QuoteVerified && PrimaryStudies.IsMatch(finding.Quote)) return (KindIn(e.StudyType)!, "quote", finding.Quote);
        if (e.AppraisalCategory == "not_empirical") return (typed, "study type", e.StudyType);
        return null;
    }

    private static readonly Regex OwnProposalEvaluated = new(
        @"\b(?:the|our)\s+proposed\b[^.]{0,60}?\b(?:is|was|are|were|has been|have been)\s+(?:evaluated|tested|validated|trained|implemented|deployed)\b" +
        @"|\b(?:the|our)\s+proposed\b[^.]{0,60}?\b(?:outperforms|achieves|achieved|demonstrates|reduces|improves)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool EvaluatesItsOwnProposal(StudyExtraction e) =>
        new[] { e.Method, e.Sample }.Concat(e.KeyFindings).Any(v => v is { QuoteVerified: true } && OwnProposalEvaluated.IsMatch(v.Quote));

    private static readonly Regex PrimaryStudies = new(@"\bprimary (?:sources|studies|papers|articles)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? KindOf(StudyExtraction e) => Classify(e)?.Kind;

    public static SortedDictionary<int, string> In(IEnumerable<StudyExtraction>? extractions)
    {
        var result = new SortedDictionary<int, string>();
        foreach (var e in extractions ?? Enumerable.Empty<StudyExtraction>())
            if (KindOf(e) is { } kind) result.TryAdd(e.ReferenceNumber, kind);
        return result;
    }

    public static int ReviewCount(IEnumerable<StudyExtraction>? extractions) => In(extractions).Count;

    public static string MethodsSentence(IReadOnlyDictionary<int, string> secondary)
    {
        if (secondary.Count == 0) return "";
        string list = string.Join(", ", secondary.Select(s => $"{Article(s.Value)} {s.Value} [{s.Key}]"));
        bool one = secondary.Count == 1;
        return $"{(one ? "One included study is a secondary study, a review of other studies" : $"{Words(secondary.Count)} included studies are secondary studies, reviews of other studies")} ({list}), decided in code from {(one ? "its" : "each")} title or from a quote of {(one ? "its" : "the")} method, sample or findings, found word for word in {(one ? "its" : "the study's")} text, that names a review design or the primary studies it reviews, together with a study type that names a review design, or from a study type that names a review design when the appraisal found the study not empirical. " +
               $"{(one ? "It summarises" : "They summarise")} the work of others and add{(one ? "s" : "")} no new evidence, so {(one ? "it is" : "they are")} labelled as secondary in Table A.2, and an answer to a research question that cites {(one ? "it" : "them")} is marked as resting on a secondary study.";
    }

    public static string? AnswerNote(string? answer, IReadOnlyDictionary<int, string>? secondary)
    {
        if (secondary is not { Count: > 0 } || string.IsNullOrWhiteSpace(answer)) return null;
        var cited = CitationSupportChecker.ReferencesIn(answer).Distinct().OrderBy(r => r).ToList();
        var reviews = cited.Where(secondary.ContainsKey).ToList();
        if (reviews.Count == 0) return null;
        string named = string.Join(" and ", reviews.Select(r => $"{Article(secondary[r])} {secondary[r]} [{r}]"));
        return reviews.Count == cited.Count
            ? $"This answer rests only on {named}, a secondary study that summarises other studies; no primary study included in this review supports it."
            : $"This answer also cites {named}, a secondary study that summarises other studies rather than adding new evidence.";
    }

    private static readonly Regex ExcludesSecondary = new(
        @"\b(?:not|non)[\s-]+(?:an?\s+)?primary\b|\bsecondary (?:studies|study|research|literature|sources)\b|(?<!\bpeer[\s-])\breview(?:s|\s+(?:articles|papers))?\b(?![\s-]+(?:process|board|committee))|\bsurvey (?:papers|articles)\b|\bliterature surveys?\b|\bmeta[\s-]?analys[ie]s\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? ExcludingCriterion(string? exclusionCriteria) =>
        Regex.Split(exclusionCriteria ?? "", @"(?<=[.;])\s+|\r?\n")
            .Select(part => part.Trim().TrimStart('-', '*', ' ').Trim())
            .FirstOrDefault(part => part.Length > 0 && ExcludesSecondary.IsMatch(part));

    private static string Article(string kind) => "aeiou".Contains(char.ToLowerInvariant(kind[0])) ? "an" : "a";

    private static string Words(int n) => n switch
    {
        2 => "Two", 3 => "Three", 4 => "Four", 5 => "Five", 6 => "Six", 7 => "Seven", 8 => "Eight", 9 => "Nine",
        _ => n.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };
}
