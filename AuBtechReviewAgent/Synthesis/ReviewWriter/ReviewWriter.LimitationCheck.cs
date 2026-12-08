// The limitations of the evidence (PRISMA 2020 item 23b) must name a limitation (issue #1179). In the Kozak rerun
// 460d00ba the section only retold three results, because its one real limitation sentence (on the designs and on what
// was read in full) was dropped in code as a reading-basis sentence. A part in which every sentence retells a result (a
// verb of finding or effect, such as found, showed, improved, reduced) and none carries a word of limitation (few, small,
// only, lack, unmeasured, bias, cannot ...) is sent back once in the closing call's soft-check budget. A sentence that
// says what the evidence rests on ("The evidence rests on two case studies.") retells nothing, so it counts as a limitation. When the kept part still names none, code opens it with what the evidence base counts in code: how many of
// the sources behind the findings have a design that cannot show cause, and how many are weak evidence on their own.
// With no such count the part is kept as written, with a note.
using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

public static partial class ReviewWriter
{
    private static readonly Regex LimitationWord = new(
        @"\b(?:limit\w*|few(?:er)?|small|single|only|lack\w*|not|no|none|without|unclear|uncertain\w*|bias\w*|heterogene\w*|inconsisten\w*|vary|varied|self[- ]report\w*|generali[sz]\w*|short|narrow\w*|weak\w*|preliminary|pilot|cannot|rarely|seldom|absen\w*|missing|scarce|sparse|modest|restrict\w*|confound\w*|gaps?|un(?:measured|tested|validated|clear|known|explored|addressed|reported|controlled|certain)|caution\w*|constrain\w*)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ResultVerb = new(
        @"\b(?:found|finds?|show(?:s|ed|n)?|report(?:s|ed)?|demonstrat\w*|achiev\w*|improv\w*|reduc\w*|increas\w*|outperform\w*|lower(?:ed)?|higher|raised?)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool NamesLimitation(string? limitations) =>
        CitationSupportChecker.SplitSentences(limitations ?? "").Any(s => LimitationWord.IsMatch(s) || !ResultVerb.IsMatch(s));

    public static string? LimitationlessProblem(string? limitations, WritingProfile profile) =>
        string.IsNullOrWhiteSpace(limitations) || NamesLimitation(limitations) ? null
            : $"the limitations of the evidence retell results and name no limitation. Say what limits the evidence: what kinds of {profile.Sources} it rests on, " +
              "what they leave unmeasured (such as field outcomes or long follow-up), how small or few the samples are, and how far the findings generalise; leave the results to the results.";

    public static string? CodeLimitation(ReviewEvidence evidence, WritingProfile profile)
    {
        int all = evidence.Sources.Count;
        if (all == 0) return null;
        int noCause = evidence.Sources.Count(s => s.CannotShowCause == true);
        int weak = evidence.Sources.Count(s => s.Weak != null);
        var parts = new[]
        {
            noCause > 0 ? $"{noCause} {(noCause == 1 ? "has a design" : "have designs")} that cannot show cause, such as cross-sectional, qualitative or case-study designs" : null,
            weak > 0 ? $"{weak} {(weak == 1 ? "is" : "are")} weak evidence on {(weak == 1 ? "its" : "their")} own, being not empirical or meeting few appraisal criteria" : null,
        }.Where(p => p != null).ToList();
        if (parts.Count == 0) return null;
        return $"Of the {all} {(all == 1 ? profile.Source : profile.Sources)} behind the findings, {string.Join(", and ", parts)}.";
    }

    public static string WithCodeLimitation(string limitations, ReviewEvidence evidence, WritingProfile profile, Action<string>? warn)
    {
        if (string.IsNullOrWhiteSpace(limitations) || NamesLimitation(limitations)) return limitations;
        if (CodeLimitation(evidence, profile) is not { } opening)
        {
            warn?.Invoke("The limitations of the evidence were kept although they still name no limitation, and the evidence base gave no count to state one in code.");
            return limitations;
        }
        warn?.Invoke($"The limitations of the evidence named no limitation, so code opened them with: \"{opening}\"");
        return $"{opening} {limitations}";
    }
}
