using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// The text of the certainty rating, all written in code: the phrase after an answer (the overall level, the number of
// sources and the concerns that lowered it), the sensitivity sentence on what an answer still rests on without each
// kind of source, the results in plain sentences, and the method. The method and the note under the table say what the
// start counts as empirical, in the words the extraction prompt gives the model (StudyExtractor, task 2), so a reader
// sees why a simulation or optimisation study counts (#1186). Shares are compared as whole percentages, so no
// floating-point equality decides a word. One level for every answer is counted in words, "Both answers ..." or "All
// three answers ..." (issue #727; run 34d1af9a wrote "Of the two answers to the research questions, two are of moderate
// certainty."). An answer that is short of studies from the start is named as such (issue #963; in run b0ead76c both
// answers rested on one study, yet the summary said no answer comes to rest on fewer than two when weak studies are
// left out). A fragile answer is named with the kind of source whose leaving out brings it below the fewest, not
// both kinds when only one does (issue #1490; Kozak run 4cbfe991 said RQ1 failed without the weak studies, though the
// table showed it kept two). Answers are named "The answer to RQ1", "Both answers" when they are all the answers there are, or "The
// answers to RQ1 and RQ3". The method is written from the rule's thresholds (PRISMA 2020 item 15); it names
// GRADE-CERQual and GRADE as the inspiration and says plainly that it is an automated approximation.
public static partial class EvidenceCertainty
{
    private static readonly string[] Small = { "no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine" };

    private static string Number(int n) => n >= 0 && n < Small.Length ? Small[n] : n.ToString(CultureInfo.InvariantCulture);
    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    private static string Count(int n, CertaintyWords w) => $"{Number(n)} {(n == 1 ? w.Source : w.Sources)}";
    private static string Refs(IEnumerable<int> refs) => string.Join(", ", refs.Select(r => $"[{r}]"));
    private static string Percent(double share)
    {
        int percent = (int)Math.Round(share * 100, MidpointRounding.AwayFromZero);
        return percent == 50 ? "half" : $"{percent.ToString(CultureInfo.InvariantCulture)}%";
    }

    private static string Phrase(CertaintyLevel overall, int n, int notEmpirical, List<CertaintyDomain> domains, CertaintyWords words)
    {
        var parts = new List<string> { Count(n, words) };
        if (notEmpirical > 0) parts.Add($"{Number(notEmpirical)} not empirical");
        foreach (var d in domains.Where(d => d.Concern == Serious))
        {
            int k = d.Sources.Count;
            string? part = d.Domain switch
            {
                Limitations => $"{Number(k)} fail{(k == 1 ? "s" : "")} most {words.Appraisal} criteria",
                AbstractOnly => $"{Number(k)} read from the abstract only",
                Relevance => $"{Number(k)} with no code on the question",
                Coherence => $"{Number(k)} placed by one coding only",
                _ => null,
            };
            if (part != null) parts.Add(part);
        }
        return $"({Word(overall)} certainty: {string.Join(", ", parts)})";
    }

    private static string SensitivitySentence(List<SensitivityCheck> checks, CertaintyWords words)
    {
        var abstractOnly = checks[0];
        var failing = checks[1];
        if (abstractOnly.Removed.Count == 0 && failing.Removed.Count == 0)
            return $"No {words.Source} behind the answer was read from the abstract only or fails more than half of its {words.Appraisal} criteria, so leaving such {words.Sources} out changes nothing.";
        string Part(SensitivityCheck c, string which)
        {
            int k = c.Removed.Count;
            string rest = c.Remaining.Count == 0 ? $"the answer would rest on no {words.Source}" : $"the answer still rests on {Count(c.Remaining.Count, words)}";
            string themes = c.ThemesWithout.Count == 0 ? "" : $", and {(c.ThemesWithout.Count == 1 ? "theme" : "themes")} {string.Join(" and ", c.ThemesWithout)} would keep none";
            return $"without the {Count(k, words)} {which} ({Refs(c.Removed)}), {rest}{themes}";
        }
        var parts = new List<string>();
        if (abstractOnly.Removed.Count > 0) parts.Add(Part(abstractOnly, "read from the abstract only"));
        if (failing.Removed.Count > 0)
            parts.Add(Part(failing, failing.Removed.Count == 1 ? $"that fails more than half of its {words.Appraisal} criteria" : $"that fail more than half of their {words.Appraisal} criteria"));
        if (abstractOnly.Removed.Count == 0) parts.Add($"none was read from the abstract only");
        else if (failing.Removed.Count == 0) parts.Add($"none fails more than half of its {words.Appraisal} criteria");
        return Cap(string.Join("; ", parts)) + ".";
    }

    public static string Summary(IReadOnlyList<CertaintyAssessment> answers, CertaintyRule? rule = null, CertaintyWords? words = null)
    {
        rule ??= CertaintyRule.Default;
        words ??= CertaintyWords.Systematic;
        if (answers.Count == 0) return "";
        var levels = new[] { "high", "moderate", "low", "very low" }
            .Select(l => (Level: l, Count: answers.Count(a => a.Overall == l))).Where(x => x.Count > 0)
            .Select(x => $"{Number(x.Count)} {(x.Count == 1 ? "is" : "are")} of {x.Level} certainty").ToList();
        int notRated = answers.Count(a => a.Overall == null);
        if (notRated > 0) levels.Add($"{Number(notRated)} {(notRated == 1 ? "is" : "are")} not rated, because no evidence bears on {(notRated == 1 ? "it" : "them")}");
        string? shared = notRated == 0 && answers.Select(a => a.Overall).Distinct().Count() == 1 ? answers[0].Overall : null;
        string head = answers.Count == 1
            ? (answers[0].Overall is { } only ? $"The answer to the research question is of {only} certainty." : "The answer to the research question is not rated, because no evidence bears on it.")
            : shared != null
                ? $"{(answers.Count == 2 ? "Both answers" : $"All {Number(answers.Count)} answers")} to the research questions are of {shared} certainty."
                : $"Of the {Number(answers.Count)} answers to the research questions, {Join(levels)}.";
        var rated = answers.Where(a => a.Overall != null).ToList();
        var thin = rated.Where(a => a.Sources.Count < rule.FewestSources).Select(a => $"RQ{a.Number}").ToList();
        bool Drops(CertaintyAssessment a, int check) => a.Sensitivity.Count > check && a.Sensitivity[check] is { Removed.Count: > 0 } c && c.Remaining.Count < rule.FewestSources;
        var fragileBy = rated.Where(a => a.Sources.Count >= rule.FewestSources && (Drops(a, 0) || Drops(a, 1)))
            .GroupBy(a => (Drops(a, 0), Drops(a, 1))).OrderByDescending(g => g.Key.Item1)
            .Select(g => (g.Key, Ids: g.Select(a => $"RQ{a.Number}").ToList())).ToList();
        var fragile = fragileBy.SelectMany(g => g.Ids).ToList();
        int held = rated.Count - thin.Count - fragile.Count;
        string leftOut = $"the {words.Sources} read from the abstract only, or those that fail more than half of their {words.Appraisal} criteria";
        string LeftOutBy((bool AbstractOnly, bool Failing) by) => by.AbstractOnly && by.Failing ? leftOut
            : by.AbstractOnly ? $"the {words.Sources} read from the abstract only" : $"the {words.Sources} that fail more than half of their {words.Appraisal} criteria";
        string tail = "";
        if (thin.Count > 0)
            tail += $" {AnswersTo(thin, answers.Count)} already {(thin.Count == 1 ? "rests" : "rest")} on fewer than {Count(rule.FewestSources, words)}, before any {words.Source} is left out.";
        tail += string.Concat(fragileBy.Select(g =>
            $" {AnswersTo(g.Ids, answers.Count)} would rest on fewer than {Count(rule.FewestSources, words)} without {LeftOutBy(g.Key)}, so {(g.Ids.Count == 1 ? "it does" : "they do")} not hold without them."));
        if (held > 0)
            tail += thin.Count + fragile.Count == 0
                ? $" No rated answer comes to rest on fewer than {Count(rule.FewestSources, words)} when {leftOut}, are left out."
                : $" {(held == 1 ? "The other rated answer does" : "The other rated answers do")} not come to rest on fewer than {Count(rule.FewestSources, words)} when {leftOut}, are left out.";
        return head + tail;
    }

    private static string AnswersTo(List<string> ids, int answers) =>
        ids.Count == 1 ? (answers == 1 ? "The answer" : $"The answer to {ids[0]}")
        : ids.Count == answers ? (ids.Count == 2 ? "Both answers" : $"All {Number(ids.Count)} answers")
        : $"The answers to {Join(ids)}";

    private static string Join(IReadOnlyList<string> parts) =>
        parts.Count <= 1 ? string.Concat(parts) : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];

    public static string EmpiricalMeaning(CertaintyWords? words = null)
    {
        words ??= CertaintyWords.Systematic;
        return $"A {words.Source} counts as empirical when it has a research question and collects or analyses data to answer it, the definition the extraction prompt gives the model; " +
               "a simulation or optimisation study that evaluates its own results meets it, while a position paper, a system description without an evaluation or a review does not.";
    }

    public const string EmpiricalNote = "Empirical: has a research question and collects or analyses data to answer it; simulation and optimisation studies that evaluate their results count.";

    public static string Method(CertaintyRule? rule = null, CertaintyWords? words = null)
    {
        rule ??= CertaintyRule.Default;
        words ??= CertaintyWords.Systematic;
        string share = Percent(rule.ConcernShare);
        return $"The certainty of the evidence behind each answer to a research question was rated in code, with no model call, by a rule inspired by GRADE-CERQual (Lewin et al., 2018) and GRADE (Guyatt et al., 2008). " +
               "It is an automated approximation, not a formal GRADE or GRADE-CERQual assessment made by people. " +
               $"The evidence behind an answer is the {words.Sources} it cites and the {words.Sources} of the themes the codebook maps to its question. " +
               $"The rating starts at high when at least {Percent(rule.HighStartShare)} of them are empirical, at moderate when at least {Percent(rule.ModerateStartShare)} are, and at low otherwise; {words.Appraisal} does not rank designs as GRADE ranks randomised trials above observational studies, so the start reflects only whether the {words.Sources} are empirical. " +
               EmpiricalMeaning(words) + " " +
               $"It is lowered by {(rule.LevelsPerConcern == 1 ? "one level" : $"{rule.LevelsPerConcern} levels")}, to very low at most, for each serious concern: more than {share} of the {words.Sources} fail more than {Percent(rule.FailShare)} of their {words.Appraisal} criteria (methodological limitations; an answer of can't tell counts as a criterion not met, since the study does not show that it meets it); " +
               $"{share} or more were read from the abstract only; more than {share} were placed in a theme of the question by only one of two independent codings of their quotes (coherence), rated only where the run has a second coding; the answer rests on {Number(rule.FewSources)} {words.Sources} or fewer, so a few {words.Sources} are never enough (adequacy of data); and more than {share} have no code that bears on the question (relevance), rated only where the codes name their questions. " +
               $"A sensitivity check counts the {words.Sources} each answer still rests on without those read from the abstract only, and without those that fail more than {Percent(rule.FailShare)} of their {words.Appraisal} criteria, and names any theme of the question that would keep none. " +
               $"The thresholds and every rating, with its reasons, are in {CertaintyFile.FileName}.";
    }
}
