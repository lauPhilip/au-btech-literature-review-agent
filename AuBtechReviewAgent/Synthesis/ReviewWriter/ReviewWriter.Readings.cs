using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Results that carry their figures, and a discussion that reads the results instead of retelling them (issue #572). In
// run 289a0d3e a theme wrote "measurable gains in productivity, defect reduction, release cycle, and security
// compliance [1]" although the extraction held the study's 38 %, 41 %, 47 % and 35 % with a verified quote; the
// discussion then retold the two themes clause by clause and read "consistent directional benefits" into two results
// that measure different things in different settings. The checks are soft (sent back at most twice, then kept with a
// note on file), so a discussion is never lost to them; an uncited sentence that claims the results agree is then left
// out in code, since it is the review's own reading and cites nothing. A theme subsection gets the same rule (#1174: the
// El-Attar rerun 983144f1 wrote "These studies agree that combining model types ... addresses limitations of
// single-model approaches" with no citation): such a sentence is sent back, and one still there is left out in code.
//
// A result is vague when it has a vague size and no figure ("measurable gains", "significant improvements") or a
// comparative on a measure ("high unsafe behavior rates", "lower latency", "coverage was higher"; issue #946: "high
// unsafe behavior rates [5]" carried the paper's main contrast with no figure behind it), while the source's verified
// finding gives figures: a percent sign, percentage points, a fold change or a multiplier. A source whose figure the
// text has already given may be referred to by its size afterwards. Each marker is judged on the text it is attached
// to: the text since the previous marker, or, for a marker that opens its clause ("[4] finds X"), the text up to the
// next one, so "high accuracy [2] with high error rates [5]" judges [5] on its own part. A paragraph retells the
// results when at least two of its sentences, and at least half of them, share most content words of the shorter
// sentence with a sentence of the results. What this review read a source from is in the ledger, not in the source
// (issue #747). After the results, a finding whose figures another answer or the discussion already gives is not asked
// for again: the figure guard allows one place after the results, and the two guards sent the Kozak discussion back in
// turn (460d00ba, #1184), so the figure guard wins and the answer refers to the result without its figure. The checks
// are public for unit tests.
public static partial class ReviewWriter
{
    public static string VerifiedFigureRule(WritingProfile profile) =>
        $"When a {profile.Source}'s verified finding gives figures (a percentage, an effect size, a fold change), report the result with those figures, as the finding states them; never write \"measurable gains\", \"significant improvements\" or the like in their place. " +
        $"A comparative such as \"high\", \"higher\" or \"lower\" (\"high error rates\") needs that figure too; when no verified finding gives one, say what the {profile.Source} measured instead of calling it high or low. " +
        "Never write a sentence that only says who reported what (\"X is reported by [5], and Y by [3]\"): say what was found.";

    public static string ReadingNotRetellingRule(WritingProfile profile) =>
        $"Do not retell the theme subsections: the results are printed above, so a paragraph that repeats them sentence by sentence is sent back. " +
        $"Claim that {profile.Sources} agree, converge or are consistent only when they measure the same outcome; results that measure different things in different settings neither agree nor conflict, so say what each measured instead. " +
        ProcessFactsRule(profile);

    private static readonly Regex VagueResult = new(
        @"\b(?:measurable|significant|substantial|considerable|notable|marked|meaningful|clear|large|strong)\s+(?:gains?|improvements?|reductions?|increases?|benefits?|effects?|savings?|speed-?ups?)\b" +
        @"|\b(?:high|higher|low|lower|greater|better|worse|improved|reduced|increased|decreased)\s+(?:[\p{L}-]+\s+){0,2}?" + Measure +
        @"|" + Measure + @"\s+(?:is|are|was|were|remains?|remained)\s+(?:\p{L}+\s+)?(?:high|higher|low|lower|better|worse)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private const string Measure = @"(?:rates?|accuracy|scores?|coverage|performance|reliability|latency|costs?|precision|recall|throughput|errors?)\b";

    private static readonly Regex QuotedFigure = new(
        @"\d+(?:[.,]\d+)?\s*(?:%|percent\b|per\s*cent\b|percentage\s+points?\b|-?fold\b|x\b|×)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? UnquantifiedFindingProblem(string text, ReviewEvidence evidence, IReadOnlySet<string>? givenElsewhere = null)
    {
        bool Placed(EvidenceFinding f) => givenElsewhere != null && FigureKeys(f.Quote, evidence.BaseFacts) is { Count: > 0 } keys && keys.All(givenElsewhere.Contains);
        var givenFor = new HashSet<int>();
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
        {
            foreach (var (reference, part) in CitedSegments(sentence))
            {
                if (givenFor.Contains(reference) || !VagueResult.IsMatch(part) || QuotedFigure.IsMatch(part)) continue;
                if (evidence.Source(reference)?.Findings.FirstOrDefault(f => QuotedFigure.IsMatch(f.Quote) && !Placed(f)) is { } finding)
                    return $"\"{sentence.Trim()}\" reports a result of [{reference}] without its figures, though its verified finding gives them: \"{finding.Value}\" (quote: \"{finding.Quote}\"). Give the figures as the finding states them.";
            }
            if (QuotedFigure.IsMatch(Regex.Replace(sentence, @"\[[^\]]*\]", ""))) givenFor.UnionWith(ThematicSynthesis.CitedIn(sentence));
        }
        return null;
    }

    private static IEnumerable<(int Reference, string Part)> CitedSegments(string sentence)
    {
        var markers = Regex.Matches(sentence, @"\[[^\]]*\]").Where(m => CitationSupportChecker.ReferencesIn(m.Value).Count > 0).ToList();
        for (int i = 0; i < markers.Count; i++)
        {
            int from = i == 0 ? 0 : markers[i - 1].Index + markers[i - 1].Length;
            string before = sentence[from..markers[i].Index];
            int end = markers[i].Index + markers[i].Length;
            string part = markers.Count == 1 ? sentence
                : Regex.IsMatch(before, @"\p{L}") ? before : sentence[end..(i + 1 < markers.Count ? markers[i + 1].Index : sentence.Length)];
            part = Regex.Replace(part, @"\[[^\]]*\]", "");
            foreach (int r in CitationSupportChecker.ReferencesIn(markers[i].Value)) yield return (r, part);
        }
    }

    private static readonly Regex AgreementClaim = new(
        @"\b(?:consistent|convergent|coherent|uniform)\s+(?:directional\s+)?(?:benefits?|gains?|results?|findings?|evidence|patterns?|picture|effects?|direction)\b" +
        @"|\babsence\s+of\s+(?:any\s+)?(?:conflict|contradiction|disagreement)s?\b|\bno\s+(?:conflict|contradiction|disagreement)s?\s+between\b" +
        @"|\b(?:results|findings|studies|sources|evidence)\s+(?:all\s+)?(?:agree|converge|corroborate|concur|align|are\s+consistent|point\s+in\s+the\s+same\s+direction)\b" +
        @"|\bcorroborat\w*|\bmutually\s+reinforc\w*",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? AgreementSentence(string text) =>
        CitationSupportChecker.SplitSentences(text ?? "").FirstOrDefault(s => AgreementClaim.IsMatch(s));

    public static string? DiscussionReadingProblem(string discussion, IEnumerable<string> themeTexts, ReviewEvidence evidence)
    {
        if (RetoldParagraph(discussion, themeTexts) is { } retold)
            return $"discussion paragraph {retold.Paragraph} retells the results (\"{retold.Sentence.Trim()}\"); the results are printed above, so say what they mean together instead of repeating them.";
        if (AgreementSentence(discussion) is { } agreement)
            return $"\"{agreement.Trim()}\" reads agreement or consistency into the results; results that measure different things in different settings neither agree nor conflict. Say what each measured, and claim agreement only between sources that measure the same outcome.";
        return CitedReadingBasisProblem(discussion, "the discussion") ?? UnquantifiedFindingProblem(discussion, evidence);
    }

    public static (int Paragraph, string Sentence)? RetoldParagraph(string discussion, IEnumerable<string> themeTexts)
    {
        var results = themeTexts.SelectMany(t => CitationSupportChecker.SplitSentences(t ?? "")).Select(ContentWords).Where(w => w.Count >= 4).ToList();
        var paragraphs = Regex.Split((discussion ?? "").Trim(), @"\n\s*\n").Where(p => p.Trim().Length > 0).ToList();
        for (int i = 0; i < paragraphs.Count; i++)
        {
            var sentences = CitationSupportChecker.SplitSentences(paragraphs[i]);
            var retold = sentences.Where(s => ContentWords(s) is { Count: >= 4 } words
                && results.Any(r => words.Count(r.Contains) >= 0.6 * Math.Min(words.Count, r.Count))).ToList();
            if (retold.Count >= 2 && retold.Count * 2 >= sentences.Count) return (i + 1, retold[0]);
        }
        return null;
    }

    public static string? UncitedAgreementProblem(string? text, string part) =>
        CitationSupportChecker.SplitSentences(text ?? "").FirstOrDefault(s => ThematicSynthesis.CitedIn(s).Count == 0 && AgreementClaim.IsMatch(s)) is { } sentence
            ? $"{part}: \"{sentence.Trim()}\" claims that the studies agree but cites none of them. Cite the studies that state it, each after its own claim, or leave the sentence out."
            : null;

    public static string WithoutUncitedAgreement(string discussion, out string? note, string part = "the discussion")
    {
        note = null;
        var dropped = new List<string>();
        var paragraphs = Regex.Split((discussion ?? "").Trim(), @"\n\s*\n").Select(p =>
        {
            var sentences = CitationSupportChecker.SplitSentences(p);
            var keep = sentences.Where(s => ThematicSynthesis.CitedIn(s).Count > 0 || !AgreementClaim.IsMatch(s)).ToList();
            dropped.AddRange(sentences.Except(keep));
            return keep.Count == sentences.Count ? p.Trim() : string.Join(" ", keep.Select(s => s.Trim()));
        }).Where(p => p.Length > 0).ToList();
        if (dropped.Count == 0) return discussion ?? "";
        note = $"{char.ToUpperInvariant(part[0])}{part[1..]} claimed agreement between results without a citation; {(dropped.Count == 1 ? "the sentence was" : "the sentences were")} left out in code: " +
               string.Join(" ", dropped.Select(d => $"\"{d.Trim()}\""));
        return string.Join("\n\n", paragraphs);
    }
}
