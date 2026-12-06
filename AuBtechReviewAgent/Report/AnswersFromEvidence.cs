using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A direct answer to every research question, in code, from the verified findings in the data extraction (#561). Run
// 289a0d3e answered none of its questions: the closing step failed its checks on every try and the answers were dropped
// with it. A finished paper now always has an answer per question (ids "RQ1", "RQ2", ...): the model's checked answer
// when there is one, and otherwise this one, which the paper says was assembled in code. It uses only what is already
// verified: the themes the codebook placed under the question (a theme without question tags bears on every question),
// and the findings tagged with the question whose quote was found word for word in the study, each with the study's
// citation and at most five per answer, those with figures first. The citation check then reads it like any other
// answer.
//
// An answer opens with a sentence that says what follows (#727; in run 34d1af9a the answers read as a run of extraction
// fragments with nothing to say they were not a synthesis), and each finding is given as what its study reports, as a
// sentence without brackets, which would read as citations. A finding whose figure a theme subsection of the results
// already gives is not quoted (#939; in run c65968f9 an assembled answer repeated "40-90%" from the results): the
// answer names the theme instead, in a sentence with no citation, since it says where the paper gives the figures and
// not what a study says.
public static class AnswersFromEvidence
{
    public const int MaxFindings = 5;

    public const string NoFindingText =
        "No verified finding in the data extraction (Table A.2) bears on this question, so the review cannot answer it from its evidence.";

    public const string AssembledSentence =
        "The answers to the research questions were assembled in code from the verified findings in the data extraction (Table A.2), because the written answers failed validation.";

    private static readonly Regex Figure = new(@"\d+(?:[.,]\d+)?\s*(?:%|percent\b|percentage\s+points?\b|-?fold\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<string> Write(IReadOnlyList<string> questions, ThematicCodebook? book, IReadOnlyList<StudyExtraction> extractions,
        IReadOnlyList<SynthesisSection>? results = null)
    {
        var sections = (results ?? Array.Empty<SynthesisSection>())
            .Select(s => (Name: ThemeName(book, s), Figures: ReviewWriter.ResultFigures(s.Text))).ToList();
        var answers = new List<string>();
        for (int i = 0; i < questions.Count; i++)
        {
            string id = $"RQ{i + 1}";
            if (book?.Unanswered?.Any(u => Same(u.Question, id)) == true)
            {
                answers.Add(ReviewWriter.UnansweredText(WritingProfile.Systematic));
                continue;
            }
            var themes = (book?.Themes ?? new()).Where(t => t.Questions is not { Count: > 0 } q || q.Any(x => Same(x, id))).ToList();
            var studies = book == null ? null : themes.SelectMany(t => t.Studies).ToHashSet();
            var findings = extractions
                .Where(e => studies == null || studies.Contains(e.ReferenceNumber))
                .SelectMany(e => ThematicSynthesis.VerifiedFindings(e).Select(f => (Reference: e.ReferenceNumber, f.Finding)))
                .Where(f => string.IsNullOrWhiteSpace(f.Finding.Question) ? questions.Count == 1 : Same(f.Finding.Question, id))
                .OrderByDescending(f => Figure.IsMatch(f.Finding.Value))
                .ThenBy(f => f.Reference)
                .ToList();
            if (findings.Count == 0)
            {
                answers.Add(NoFindingText);
                continue;
            }
            List<string> WhereGiven(string value) => ReviewWriter.ResultFigures(value)
                .SelectMany(figure => sections.Where(s => s.Figures.Contains(figure)).Select(s => s.Name)).ToList();
            var given = findings.SelectMany(f => WhereGiven(f.Finding.Value)).Distinct().ToList();
            var quoted = findings.Where(f => WhereGiven(f.Finding.Value).Count == 0).Take(MaxFindings).ToList();
            answers.Add(Lead(themes) + string.Join(" ", quoted.Select(f => $"Study [{f.Reference}] reports: {Sentence(f.Finding.Value)}.")) +
                (given.Count == 0 ? "" : (quoted.Count > 0 ? " " : "") + FiguresGivenSentence(given, quoted.Count == 0)));
        }
        return answers;
    }

    public static string Lead(IReadOnlyList<Theme> themes)
    {
        string from = themes.Count switch
        {
            0 => "",
            1 => $", from the theme \"{themes[0].Name.Trim()}\"",
            _ => $", from the themes {string.Join(", ", themes.Take(themes.Count - 1).Select(t => $"\"{t.Name.Trim()}\""))} and \"{themes[^1].Name.Trim()}\"",
        };
        return $"This answer is not a synthesis: it lists the verified findings on this question{from}, as the studies state them. ";
    }

    public static string FiguresGivenSentence(IReadOnlyList<string> themes, bool all)
    {
        string where = themes.Count == 1 ? $"the theme \"{themes[0]}\""
            : $"the themes {string.Join(", ", themes.Take(themes.Count - 1).Select(t => $"\"{t}\""))} and \"{themes[^1]}\"";
        return all
            ? $"Every finding on this question gives a figure that the results already give, in {where}, so this answer does not repeat them."
            : $"The findings that give a figure the results already give are not repeated here; they are in {where}.";
    }

    private static string ThemeName(ThematicCodebook? book, SynthesisSection section) =>
        (book?.Themes.FirstOrDefault(t => t.Id == section.ThemeId)?.Name ?? section.Heading).Trim();

    private static bool Same(string? a, string id) => a?.Trim().Equals(id, StringComparison.OrdinalIgnoreCase) == true;

    private static string Sentence(string value)
    {
        string text = Regex.Replace(value.Replace('[', '(').Replace(']', ')'), @"\s+", " ").Trim().TrimEnd('.', ';', ':', ',');
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }
}
