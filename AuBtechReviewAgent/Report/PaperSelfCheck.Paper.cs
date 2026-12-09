using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Checks 2, 3 and 6 of the paper's self-check: every research question has an answer, the closing parts are there, and
// the included studies are cited. Run 50e9a8e3 had no discussion, no limitations and no conclusion because the
// discussion failed a check, and nothing in the paper said so; a reader saw only a gap.
//
// An answer passes when it cites a source or says plainly why the evidence cannot answer the question. A missing or
// empty closing part is a fault unless the paper owns up to it, and a paper with no conclusion is a fault whatever it
// says. The notice printed in code in place of a part that could not be written (the conclusion's when the closing step
// failed, #803; the discussion's when every try failed, #943) is not the part, so the part counts as missing. Check 6
// lists the included sources the results and discussion never cite, and the themes that rest on one source, each with
// its reason. When the answers are not printed and the conclusion stands in for them (AnswersInConclusion), a question
// the conclusion does not answer is a fault, read as the writer reads it (ReviewWriter.UnansweredQuestions, for two or
// more questions; issue #1201). A rapid brief (decision 0021) expects only its findings, and its questions are covered
// by the findings and gaps, not by separate answers, so check 2 passes and says so.
public static partial class PaperSelfCheck
{
    private static readonly Regex SaysWhyUnanswered = new(
        @"\b(?:can ?not|could not|does not|do not|did not)\s+(?:be\s+)?answer|\bnone of the\b.*\bbears?\b|\bno (?:included )?(?:study|studies|source|sources|finding|findings|evidence)\b.*\b(?:bears?|address|answer|report)|\b(?:not enough|insufficient) evidence\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SaysPartFailed = new(@"\b(?:could not be written|was not written|were not written|is missing|are missing)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    internal static bool HoldsItsFailureNotice(string? text, string name) =>
        Regex.IsMatch(text ?? "", $@"\b{Regex.Escape(name)}\b[^.]*\b(?:could not be written|was not written|were not written)\b", RegexOptions.IgnoreCase);

    internal static bool IsEmpty(string? text) => string.IsNullOrWhiteSpace(text) || text.Trim() == "Pending...";

    internal static PaperCheck AnswersCheck(PaperCheckInput input)
    {
        var check = new PaperCheck
        {
            Id = "answers",
            Title = "Every research question answered",
            Explanation = $"Each research question should have its own answer that cites at least one {input.Source}. " +
                "When the evidence cannot answer a question, the answer should say so plainly rather than be left out.",
        };
        if (input.Brief && input.Questions.Count > 0)
        {
            check.Explanation = "A rapid brief answers its questions through its findings and the gaps in the evidence; it has no separate answers (decision 0021).";
            check.Summary = $"A rapid brief has no separate answers; its findings and gaps cover the {Plural(input.Questions.Count, "question", "questions")}.";
            return check;
        }
        if (input.Questions.Count == 0)
        {
            check.Summary = "The review set no research questions, so there is nothing to answer.";
            return check;
        }
        var outcomes = new List<string>();
        foreach (var q in input.Questions)
        {
            string field = input.Of(PaperPartKind.Answer).FirstOrDefault(p => p.Text == q.Answer)?.Field ?? "";
            if (IsEmpty(q.Answer))
            {
                outcomes.Add(CheckOutcome.Fault);
                check.Evidence.Add(new(q.Id, field, Short(q.Question), "The paper gives no answer to this question."));
            }
            else if (ThematicSynthesis.CitedIn(q.Answer).Count > 0)
                outcomes.Add(CheckOutcome.Pass);
            else if (SaysWhyUnanswered.IsMatch(q.Answer))
            {
                outcomes.Add(CheckOutcome.Note);
                check.Evidence.Add(new(q.Id, field, Short(q.Answer), "The evidence does not answer this question, and the answer says so."));
            }
            else
            {
                outcomes.Add(CheckOutcome.Fault);
                check.Evidence.Add(new(q.Id, field, Short(q.Answer), $"The answer cites no {input.Source} and does not say why."));
            }
        }
        if (input.AnswersInConclusion)
        {
            var conclusion = input.Of(PaperPartKind.Conclusion).FirstOrDefault();
            foreach (int i in ReviewWriter.UnansweredQuestions(conclusion?.Text, input.Questions.Select(q => q.Question).ToList()))
            {
                outcomes[i] = CheckOutcome.Fault;
                check.Evidence.Add(new(input.Questions[i].Id, conclusion?.Field ?? "", Short(input.Questions[i].Question),
                    "The answers are not printed, and the conclusion that stands in for them does not answer this question."));
            }
        }
        check.Outcome = Worst(outcomes.ToArray());
        int answered = outcomes.Count(o => o == CheckOutcome.Pass);
        check.Summary = check.Outcome == CheckOutcome.Pass
            ? $"All {Plural(input.Questions.Count, "question has", "questions have")} a cited answer."
            : $"{answered} of {Plural(input.Questions.Count, "question has", "questions have")} a cited answer.";
        return check;
    }

    internal static PaperCheck PartsCheck(PaperCheckInput input)
    {
        var check = new PaperCheck
        {
            Id = "parts",
            Title = "Discussion and closing parts present",
            Explanation = "A review needs its discussion, the limitations of the evidence, the implications, the directions for future research and a conclusion. " +
                "If one of them could not be written, the paper should say so, so the reader does not take the gap for the review's view.",
        };
        if (input.Brief)
        {
            check.Title = "Findings present";
            check.Explanation = "A rapid brief has no discussion and no closing parts (decision 0021): its findings should be there, and its gaps and limitations are written in code.";
        }
        bool owned = input.Parts.Any(p => SaysPartFailed.IsMatch(p.Text ?? ""));
        var outcomes = new List<string>();
        foreach (var (kind, name) in input.ExpectedParts)
        {
            var parts = input.Of(kind).ToList();
            bool noConclusion = kind == PaperPartKind.Conclusion;
            if (parts.Count == 0 || parts.All(p => IsEmpty(p.Text) || HoldsItsFailureNotice(p.Text, name)))
            {
                outcomes.Add(owned && !noConclusion ? CheckOutcome.Note : CheckOutcome.Fault);
                check.Evidence.Add(new(char.ToUpperInvariant(name[0]) + name[1..], parts.FirstOrDefault()?.Field ?? "", "",
                    owned && !noConclusion ? $"The {name} is missing, and the paper says a part could not be written." : owned ? $"The {name} is missing; the paper says why, but a paper without a conclusion is not one a reader would accept." : $"The {name} is missing, and the paper does not say so."));
                continue;
            }
            int words = parts.Sum(p => Regex.Matches(p.Text, @"\S+").Count);
            if (words < 15)
            {
                outcomes.Add(CheckOutcome.Note);
                check.Evidence.Add(new(parts[0].Name, parts[0].Field, Short(parts[0].Text), $"The {name} has only {Plural(words, "word", "words")}."));
            }
        }
        check.Outcome = Worst(outcomes.ToArray());
        int missing = check.Evidence.Count(e => e.Detail.Contains("is missing"));
        check.Summary = missing > 0 ? $"{Plural(missing, "part is", "parts are")} missing."
            : check.Evidence.Count > 0 ? "All parts are there, but some are very short."
            : input.ExpectedParts.Count == 1 ? "The part is there." : $"All {input.ExpectedParts.Count} parts are there.";
        return check;
    }

    internal static PaperCheck CoverageCheck(PaperCheckInput input)
    {
        var check = new PaperCheck
        {
            Id = "coverage",
            Title = $"Included {input.Sources} cited",
            Explanation = $"Every included {input.Source} should be cited somewhere in the results or the discussion, or the paper should say why not. " +
                $"A theme that rests on a single {input.Source} should have a reason on file, because one {input.Source} is thin ground for a theme.",
        };
        var cited = input.Of(PaperPartKind.Overview, PaperPartKind.Theme, PaperPartKind.Discussion).SelectMany(p => ThematicSynthesis.CitedIn(p.Text)).ToHashSet();
        var uncited = input.Included.Where(r => !cited.Contains(r)).OrderBy(r => r).ToList();
        var outcomes = new List<string>();
        foreach (var r in uncited)
        {
            bool reason = input.NotCitedReasons.TryGetValue(r, out var why) && !string.IsNullOrWhiteSpace(why);
            outcomes.Add(reason ? CheckOutcome.Note : CheckOutcome.Fault);
            check.Evidence.Add(new("Results and discussion", "", $"[{r}]", reason ? $"Not cited: {why}" : "Not cited, and no reason is on file."));
        }
        foreach (var theme in input.Themes.Where(t => t.Sources.Distinct().Count() == 1))
        {
            bool reason = !string.IsNullOrWhiteSpace(theme.SingleSourceReason);
            outcomes.Add(reason ? CheckOutcome.Note : CheckOutcome.Fault);
            check.Evidence.Add(new("Theme: " + theme.Name, "", $"[{theme.Sources[0]}]",
                reason ? $"Rests on one {input.Source}: {theme.SingleSourceReason}" : $"Rests on one {input.Source}, and no reason is on file."));
        }
        check.Outcome = Worst(outcomes.ToArray());
        int single = input.Themes.Count(t => t.Sources.Distinct().Count() == 1);
        check.Summary = $"{input.Included.Count - uncited.Count} of {Plural(input.Included.Count, input.Source, input.Sources)} cited" +
            (uncited.Count > 0 ? $"; {RefList(uncited)} not" : "") +
            (single > 0 ? $"; {Plural(single, "theme rests", "themes rest")} on one {input.Source}." : ".");
        return check;
    }
}
