using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

/// <summary>
/// A citation marker is not a sentence's subject, and a review is named as a review (issue #950). Run 07eda61c's answer to
/// RQ2 ended "The evidence covers security compliance gains [1]; [7] demonstrates budget bound preservation.": two
/// fragments, the second with a bare marker as its subject. The same answer listed its studies by kind ("Frameworks with
/// empirical evaluation [5], in-depth case studies [4], and systematic reviews [3] add ..."), so a reader took the
/// systematic review [3] for one of the frameworks. Both stood in the conclusion's answers, the paper's most read part.
/// </summary>
public static partial class ReviewWriter
{
    /// <summary>The prompt rule that keeps a marker out of the subject (issue #950) and names a source once per clause (issue #674).</summary>
    public static string MarkerSubjectRule(WritingProfile profile) =>
        $"Never make a marker the subject of a sentence or clause (\"[4] identifies X\", \"...; [7] demonstrates Y\"): put the marker after the claim it backs (\"X [4]\"), or after the {profile.Source} named by its kind (\"a case study [4] identifies X\"). " +
        $"Name a {profile.Source} once per clause: not \"a case study [4] identifies X [4]\" or \"Li et al. identify X [4]\".";

    // A bare marker before a word: at the start of a sentence any word, after a semicolon, colon or an opening clause a verb.
    private static readonly Regex OpeningMarkerSubject = new(
        @"^\s*(\[\d+(?:\s*[,–-]\s*\d+)*\])[ \t]+(\p{Ll}+)\b", RegexOptions.Compiled);
    private static readonly Regex ClauseMarkerSubject = new(
        @"(?:[;:]|(?<=[^\]\s]),)[ \t]+(\[\d+(?:\s*[,–-]\s*\d+)*\])[ \t]+(?!(?:as|thus|this|its|plus|across|us|is)\b)(\p{Ll}+(?:s|ed))\b", RegexOptions.Compiled);

    private static readonly Regex AbbreviationEnd = new(@"\b(?:al|e\.g|i\.e)\.$", RegexOptions.Compiled);

    /// <summary>
    /// The first sentence of <paramref name="text"/> whose sentence or clause has a bare marker as its subject ("[7]
    /// demonstrates", "gains [1]; [7] demonstrates"), as a message, or null (issue #950). "Smith et al. [7] show" and
    /// "a case study [7] shows" name the source and pass. Public for unit tests.
    /// </summary>
    public static string? MarkerSubjectProblem(string? text, string part, WritingProfile? profile = null)
    {
        string source = (profile ?? WritingProfile.Systematic).Source;
        var sentences = CitationSupportChecker.SplitSentences(text ?? "");
        for (int i = 0; i < sentences.Count; i++)
        {
            string sentence = sentences[i];
            // The split breaks "Smith et al. [7] show X." after "al.", so a marker there follows a name.
            var m = i > 0 && AbbreviationEnd.IsMatch(sentences[i - 1]) ? Match.Empty : OpeningMarkerSubject.Match(sentence);
            if (!m.Success) m = ClauseMarkerSubject.Match(sentence);
            if (!m.Success) continue;
            return $"{part}: \"{sentence.Trim()}\" makes the marker its subject (\"{m.Groups[1].Value} {m.Groups[2].Value}\"), so it reads as a fragment. " +
                   $"State the finding with the marker after it (\"X {m.Groups[1].Value}\"), or name the {source} by its kind (\"a case study {m.Groups[1].Value} shows X\"), in a full sentence.";
        }
        return null;
    }

    /// <summary>The first part of a closing answer, the answers included, whose subject is a bare marker, or null (issue #950).</summary>
    private static string? ClosingMarkerSubjectProblem(ClosingAnswer a, WritingProfile profile) =>
        new (string Part, string? Text)[] { ("the limitations", a.Limitations), ("the implications", a.Implications), ("the future research", a.FutureResearch), ("the conclusion", a.Conclusion) }
            .Concat((a.Answers ?? new()).Select<string, (string Part, string? Text)>((t, i) => ($"answer {i + 1}", t)))
            .Select(p => MarkerSubjectProblem(p.Text, p.Part, profile)).FirstOrDefault(p => p != null);

    /// <summary>
    /// The prompt rule that names an earlier review in the answers as a review and asks for claims, not studies listed by
    /// kind (issue #950); empty when the run included no review, so the prompt is as before.
    /// </summary>
    public static string AnswerReviewsRule(ReviewEvidence evidence, WritingProfile profile)
    {
        if (evidence.SecondaryStudies.Count == 0) return "";
        bool one = evidence.SecondaryStudies.Count == 1;
        string list = string.Join(", ", evidence.SecondaryStudies.OrderBy(s => s.Key).Select(s => $"[{s.Key}] ({s.Value})"));
        return $" In the answers, name {list} as {(one ? "a review" : "reviews")} (\"an earlier systematic review [n] reports X\"), never as a framework, tool or primary {profile.Source}, " +
               $"and do not list the {profile.Sources} by kind (\"frameworks [5], case studies [4] and reviews [3] add X\"): state what the evidence shows, each marker after the claim it backs.";
    }
}
