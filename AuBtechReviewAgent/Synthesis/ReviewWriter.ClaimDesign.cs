using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

/// <summary>
/// Whether a study's design can show cause (issue #847), from the extraction. The design is recorded twice: as free
/// text the authors use (<see cref="StudyExtraction.StudyType"/>, "survey", "controlled experiment") and as one of the
/// MMAT categories (<see cref="StudyExtraction.AppraisalCategory"/>). The free text is read first, because it is the more
/// exact: a design that can show cause (an experiment, a trial, a quasi-experiment, a longitudinal or cohort study)
/// settles it as false even when a case study is named beside it. Then a design that cannot (cross-sectional, survey,
/// interview, focus group, qualitative, case study, descriptive) settles it as true. Failing both, the MMAT category
/// decides: qualitative and quantitative descriptive cannot show cause.
/// </summary>
public static class StudyDesign
{
    private static readonly Regex CanShowCause = new(
        @"experiment|randomi[sz]ed|\brct\b|\btrials?\b|quasi|controlled|longitudinal|cohort|before.and.after|intervention",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex CannotShowCause = new(
        @"cross.sectional|survey|questionnaire|interview|focus group|qualitative|case.stud|ethnograph|grounded theory|thematic analysis|descriptive",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    /// <summary>
    /// True when the study's design is cross-sectional, qualitative, descriptive or a case study, so it cannot show that
    /// one thing causes another; false when it can or the design is not known; null without a usable extraction.
    /// </summary>
    public static bool? CannotShowCauseOf(StudyExtraction? e)
    {
        if (e == null || e.Error != null) return null;
        string type = e.StudyType ?? "";
        if (CanShowCause.IsMatch(type)) return false;
        if (CannotShowCause.IsMatch(type)) return true;
        return e.AppraisalCategory is "qualitative" or "quantitative_descriptive";
    }
}

public static partial class ReviewWriter
{
    // "leads to", "improves", "reduces", "causes", "results in" and their past tenses: a sentence that states cause.
    private static readonly Regex CauseVerbs = new(
        @"\b(?:leads?\s+to|led\s+to|improv(?:es|ed)|reduc(?:es|ed)|caus(?:es|ed)|result(?:s|ed)\s+in)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    // "reported reduced stress", "was improved", "with improved access": a participle, not a claim of cause.
    private static readonly Regex ParticipleBefore = new(
        @"\b(?:was|were|is|are|be|been|reported|reporting|perceived|experienced|with|of|in|a|an|the|their|its|and|or|by|for)\s+$", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    /// <summary>The verb in a sentence that states cause, or null. Quoted text, a negated verb and a participle are not read as cause.</summary>
    public static string? CauseVerbIn(string sentence)
    {
        string text = WithoutQuotes(sentence);
        foreach (Match m in CauseVerbs.Matches(text))
        {
            string before = text[..m.Index], after = text[(m.Index + m.Length)..];
            if (IsNegated(before)) continue;
            string word = m.Value.ToLowerInvariant();
            if (word.StartsWith("caus") && (NounBefore.IsMatch(before) || OfAfter.IsMatch(after))) continue;
            if ((word.StartsWith("improv") || word.StartsWith("reduc")) && word.EndsWith("ed") && ParticipleBefore.IsMatch(before)) continue;
            return Regex.Replace(m.Value, @"\s+", " ");
        }
        return null;
    }

    /// <summary>
    /// The first sentence that states cause while it cites only studies whose design cannot show it, or null (issue #847).
    /// <paramref name="cannotShowCause"/> says per reference number whether its design cannot (true), can or is not known
    /// (false), or has no extraction (null). A sentence that cites one study with another design, or none, is not judged.
    /// </summary>
    public static string? DesignClaimProblem(string? text, Func<int, bool?> cannotShowCause, string part)
    {
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
        {
            var refs = CitationSupportChecker.ReferencesIn(sentence);
            if (refs.Count == 0 || !refs.All(r => cannotShowCause(r) == true)) continue;
            if (CauseVerbIn(sentence) is not { } verb) continue;
            return $"{part}: \"{sentence.Trim()}\" says \"{verb}\", but it cites only cross-sectional, qualitative, descriptive or case-study designs ({string.Join(", ", refs.Select(r => $"[{r}]"))}), which cannot show cause. " +
                   "Write \"was associated with\" or \"participants reported\" instead.";
        }
        return null;
    }

    /// <summary>The prompt rule on cause and design; empty when the module gives no design for any source (<paramref name="designsKnown"/> false).</summary>
    public static string DesignClaimRule(bool designsKnown, WritingProfile profile) =>
        !designsKnown ? ""
            : $"A sentence that cites only {profile.Sources} of a cross-sectional, qualitative, descriptive or case-study design (the study type above says which) does not say that one thing \"leads to\", \"improves\", \"reduces\", \"causes\" or \"results in\" another: it says \"was associated with\" or \"participants reported\". Code sends such a sentence back once.";
}
