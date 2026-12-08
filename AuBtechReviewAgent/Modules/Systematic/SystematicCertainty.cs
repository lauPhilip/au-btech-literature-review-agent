using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The systematic review's input to the certainty rating (EvidenceCertainty): each answer to a research question with
// the studies it cites and the themes the codebook maps to its question, and each study's MMAT appraisal and reading
// basis from the extraction. Computed from the run's files whenever the report is shown or archived, so the ratings
// follow the reviewer's checked edits and older runs get them too. Without answers to research questions there are no
// ratings.
//
// Coherence rests on the studies whose place in a question's themes the two independent codings disagree on, read from
// the second coding's lines ("Study 3, T1 (Name): first coding only", ThematicSynthesis.CompareCodings); without a
// usable second coding coherence is reported as not assessed. A secondary study is marked as such, since the table
// marks it (#988). A study with no text (not appraised) is marked as one whose design was not read, so the start of the
// rating leaves it out instead of counting it as not empirical (#1198). A criterion answered "can't tell" counts as not
// met, so a study that meets fewer than half of its criteria fails its appraisal (#1168). A theme whose subsection could
// not be written is not evidence the paper reports, so it is left out of the answer's sources, and an answer that then
// cites no study and has no theme behind it is not rated: Tasarsu run 368c1e4c printed "The results do not answer ...
// (high certainty: 33 studies)" over a theme that was missing from the paper (#1299).
public static class SystematicCertainty
{
    public static CertaintyFile? Assess(PrismaReport report, ThematicCodebook? book, IReadOnlyList<StudyExtraction>? extractions, CertaintyRule? rule = null)
    {
        if (report.ResearchAnswers is not { Count: > 0 } answers) return null;
        rule ??= CertaintyRule.Default;
        string unansweredText = ReviewWriter.UnansweredText(WritingProfile.Systematic);
        var questions = answers.Select(a =>
        {
            string id = ReviewWriter.QuestionId(a.Number - 1);
            var why = book?.Unanswered?.FirstOrDefault(u => string.Equals(u.Question.Trim(), id, StringComparison.OrdinalIgnoreCase));
            var themes = (book?.Themes ?? new List<Theme>())
                .Where(t => t.Questions?.Contains(id, StringComparer.OrdinalIgnoreCase) == true && !Unwritten(book!, t.Id))
                .Select(t => new CertaintyTheme(t.Id, t.Name, t.Studies.Distinct().OrderBy(r => r).ToList())).ToList();
            var cited = ThematicSynthesis.CitedIn(a.Answer).ToList();
            string? notRated = why != null ? $"No evidence bears on this question ({why.Reason.Trim().TrimEnd('.')}), so it was answered in code and there is nothing to rate."
                : a.Answer?.Trim() == unansweredText ? "No evidence bears on this question, so it was answered in code and there is nothing to rate."
                : cited.Count == 0 && themes.Count == 0 ? "The answer cites no study and no theme reported in the results bears on this question, so there is nothing to rate." : null;
            return new CertaintyQuestion(a.Number, id, a.Question, a.Answer ?? "", cited, themes, notRated,
                Contested(book, themes.Select(t => t.Id)));
        }).ToList();
        var sources = Sources(book, extractions ?? Array.Empty<StudyExtraction>(), rule);
        return new CertaintyFile
        {
            Method = EvidenceCertainty.Method(rule),
            Rule = rule,
            Answers = EvidenceCertainty.Assess(questions, sources, rule),
        };
    }

    private static bool Unwritten(ThematicCodebook book, string themeId) =>
        book.Coverage.Any(c => c.ThemeId == themeId && c.FillPass == ThematicSynthesis.UnwrittenTheme);

    private static readonly Regex Disagreement = new(@"^Study (\d+), (\S+) \(", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static List<int>? Contested(ThematicCodebook? book, IEnumerable<string> themeIds)
    {
        if (book?.SecondCoding is not { Error: null, CellsCompared: > 0 } second) return null;
        var ids = themeIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return second.Disagreements.Select(d => Disagreement.Match(d))
            .Where(m => m.Success && ids.Contains(m.Groups[2].Value))
            .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
            .Distinct().OrderBy(r => r).ToList();
    }

    public static List<CertaintySource> Sources(ThematicCodebook? book, IEnumerable<StudyExtraction> extractions, CertaintyRule? rule = null)
    {
        rule ??= CertaintyRule.Default;
        return extractions.GroupBy(e => e.ReferenceNumber).Select(g => g.First()).Select(e =>
        {
            bool usable = e.Error == null;
            bool empirical = usable && !string.IsNullOrWhiteSpace(e.AppraisalCategory)
                && e.AppraisalCategory is not ("not_empirical" or StudyExtractor.NotAppraised);
            int notMet = e.Appraisal.Count(a => a.Answer != "yes");
            bool fails = usable && e.Appraisal.Count > 0 && notMet > rule.FailShare * e.Appraisal.Count;
            var tags = book?.Codes.Where(c => c.Reference == e.ReferenceNumber && c.Questions != null).ToList();
            IReadOnlyCollection<string>? questions = tags is { Count: > 0 } ? tags.SelectMany(c => c.Questions!).Distinct(StringComparer.OrdinalIgnoreCase).ToList() : null;
            return new CertaintySource(e.ReferenceNumber, empirical, e.EvidenceBasis is "abstract only" or StudyExtractor.NoText, fails, questions,
                Secondary: SecondaryStudy.KindOf(e) != null, DesignRead: e.AppraisalCategory != StudyExtractor.NotAppraised && e.EvidenceBasis != StudyExtractor.NoText);
        }).ToList();
    }
}
