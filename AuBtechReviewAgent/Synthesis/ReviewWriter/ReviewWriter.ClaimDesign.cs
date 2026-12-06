using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Whether a study's design can show cause (issue #847), from the extraction, and the check that a sentence does not
// state cause from studies that cannot show it. The design is recorded twice: as free text the authors use
// (StudyExtraction.StudyType, "survey", "controlled experiment") and as one of the MMAT categories
// (StudyExtraction.AppraisalCategory). The free text is read first, because it is the more exact: a design that can
// show cause (an experiment, a trial, a quasi-experiment, a longitudinal or cohort study) settles it as "can" even when
// a case study is named beside it. Then a design that cannot (cross-sectional, survey, interview, focus group,
// qualitative, case study, descriptive) settles it as "cannot". Failing both, the MMAT category decides: qualitative
// and quantitative descriptive cannot show cause. Without a usable extraction it is not known.
//
// A sentence states cause with "leads to", "improves", "reduces", "causes", "results in" and their past tenses. Quoted
// text, a negated verb and a participle ("reported reduced stress", "was improved", "with improved access") are not
// read as cause. Only a sentence that cites studies whose design cannot show cause, and no study with another design or
// none, is judged. The prompt rule is left out when the module gives no design for any source.
public static class StudyDesign
{
    private static readonly Regex CanShowCause = new(
        @"experiment|randomi[sz]ed|\brct\b|\btrials?\b|quasi|controlled|longitudinal|cohort|before.and.after|intervention",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex CannotShowCause = new(
        @"cross.sectional|survey|questionnaire|interview|focus group|qualitative|case.stud|ethnograph|grounded theory|thematic analysis|descriptive",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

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
    private static readonly Regex CauseVerbs = new(
        @"\b(?:leads?\s+to|led\s+to|improv(?:es|ed)|reduc(?:es|ed)|caus(?:es|ed)|result(?:s|ed)\s+in)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex ParticipleBefore = new(
        @"\b(?:was|were|is|are|be|been|reported|reporting|perceived|experienced|with|of|in|a|an|the|their|its|and|or|by|for)\s+$", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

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

    public static string DesignClaimRule(bool designsKnown, WritingProfile profile) =>
        !designsKnown ? ""
            : $"A sentence that cites only {profile.Sources} of a cross-sectional, qualitative, descriptive or case-study design (the study type above says which) does not say that one thing \"leads to\", \"improves\", \"reduces\", \"causes\" or \"results in\" another: it says \"was associated with\" or \"participants reported\". Code sends such a sentence back once.";
}
