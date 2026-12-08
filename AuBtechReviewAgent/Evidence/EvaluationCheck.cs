using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Finds included studies whose text shows no result where the protocol asks for one (issue #1173). In a real run a
// study with "not reported" findings and only "planned simulations" as its method was included by both screenings and
// then cited for findings, although the inclusion criteria required a documented evaluation. A study is held back when
// the inclusion criteria ask for an evaluation (evaluated, empirical, validated, experiment, measured, tested, outcomes),
// its extraction ran without error on some text, it has no key finding whose quote was found in its text, and it either
// is not empirical by the appraisal or reports no sample. Such a study is left out of the coding and every theme, with
// the reason on file in thematic-codebook.json, so the writing never cites it for a finding; it stays counted as
// included, since the tool does not exclude a study on its full text (the flow diagram says so), and the reason asks the
// reviewer to check it against the criteria. A study with no text at all is left to its own note (#1183).
public static class EvaluationCheck
{
    private static readonly Regex AsksForEvaluation = new(
        @"\b(?:evaluat\w*|empiric\w*|validat\w*|experiment\w*|measur\w*|tested|testing|outcomes?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool CriteriaAskForEvaluation(string? inclusion) => AsksForEvaluation.IsMatch(inclusion ?? "");

    public static bool ShowsNoResult(StudyExtraction? e) =>
        e is { Error: null } && e.EvidenceBasis != StudyExtractor.NoText
        && ThematicSynthesis.VerifiedFindings(e).Count == 0
        && (e.AppraisalCategory == "not_empirical" || NotReported(e.Sample));

    public const string Reason = "its text reports no findings and no evaluation, although the inclusion criteria ask for one, so it is not used as evidence; check whether it meets the criteria";

    public static List<UncodedStudy> HeldBack(IEnumerable<ReferencedPaper> papers, IEnumerable<StudyExtraction>? extractions, string? inclusion)
    {
        if (!CriteriaAskForEvaluation(inclusion)) return new();
        var byRef = (extractions ?? Enumerable.Empty<StudyExtraction>()).GroupBy(e => e.ReferenceNumber).ToDictionary(g => g.Key, g => g.First());
        return papers.Where(p => ShowsNoResult(byRef.GetValueOrDefault(p.ReferenceNumber)))
            .Select(p => new UncodedStudy(p.ReferenceNumber, Reason)).OrderBy(u => u.Reference).ToList();
    }

    private static bool NotReported(EvidencedValue? v) =>
        v == null || !v.QuoteVerified || string.IsNullOrWhiteSpace(v.Value) || v.Value.Trim().Equals("not reported", StringComparison.OrdinalIgnoreCase);
}
