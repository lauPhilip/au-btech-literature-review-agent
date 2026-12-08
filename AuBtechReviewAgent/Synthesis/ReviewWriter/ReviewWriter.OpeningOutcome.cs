using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A paragraph's opening sentence may not claim a change its cited findings did not measure (issue #1276, split from
// #1174). In the El-Attar rerun 983144f1 a theme opened on "False positive reduction emerges as a consistent benefit"
// and cited a study whose finding was that about 55% of high-severity alerts are false positives: a share of the
// alerts, not a reduction. The per-sentence citation check passed it, since the quote was there. An opening that
// claims a fall (reduce, decrease, lower, fewer, cut) or a rise (improve, increase, higher, faster, better) is held to
// the verified findings of the studies it cites: at least one of them must report a change in the same direction. An
// opening without a citation, or whose cited studies have no verified findings, is left to the support check. The
// check is soft: the subsection is sent back with the findings named, and kept with a note if the claim stays.
public static partial class ReviewWriter
{
    private static readonly Regex Fall = new(
        @"\b(?:reduc\w*|decreas\w*|lower\w*|fewer|cut(?:s|ting)?|declin\w*|drop(?:s|ped|ping)?|minimi[sz]\w*|mitigat\w*|less(?:en\w*)?|shorter|smaller)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Rise = new(
        @"\b(?:improv\w*|increas\w*|higher|rais(?:e|es|ed|ing)|boost\w*|enhanc\w*|gains?|faster|better|outperform\w*|speed(?:s|ed)?[- ]up)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? OpeningOutcomeProblem(string? text, ReviewEvidence evidence, string part)
    {
        foreach (string paragraph in (text ?? "").Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            string? opening = CitationSupportChecker.SplitSentences(paragraph).FirstOrDefault(s => s.Trim().Length > 0)?.Trim();
            if (opening == null) continue;
            var findings = CitationSupportChecker.ReferencesIn(opening).Distinct()
                .SelectMany(r => (evidence.Source(r)?.Findings ?? Array.Empty<EvidenceFinding>()).Select(f => (Ref: r, f.Value, f.Quote)))
                .ToList();
            if (findings.Count == 0) continue;
            foreach (var (direction, words) in new[] { ("a fall", Fall), ("a rise", Rise) })
            {
                var claimed = words.Match(opening);
                if (!claimed.Success || findings.Any(f => words.IsMatch(f.Value) || words.IsMatch(f.Quote))) continue;
                string named = string.Join("; ", findings.Take(3).Select(f => $"[{f.Ref}] \"{f.Value.Trim()}\""));
                return $"{part}: the opening \"{opening}\" claims {direction} (\"{claimed.Value}\"), but no verified finding of the studies it cites reports one: {named}. " +
                       "Open on what those findings measured, or cite the studies that report the change.";
            }
        }
        return null;
    }
}
