using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A citation marker is not a sentence's subject, and a review is named as a review (issue #950). Run 07eda61c's answer
// to RQ2 ended "The evidence covers security compliance gains [1]; [7] demonstrates budget bound preservation.": two
// fragments, the second with a bare marker as its subject. The same answer listed its studies by kind ("Frameworks with
// empirical evaluation [5], in-depth case studies [4], and systematic reviews [3] add ..."), so a reader took the
// systematic review [3] for one of the frameworks. Both stood in the conclusion's answers, the paper's most read part.
//
// The prompt keeps a marker out of the subject and names a source once per clause (issue #674); it names an earlier
// review as a review and asks for claims, not studies listed by kind, and that rule is empty when the run included no
// review, so the prompt is as before. A bare marker is a subject at the start of a sentence before any word, or after a
// semicolon, a colon or an opening clause before a verb. "Smith et al. [7] show" and "a case study [7] shows" name the
// source and pass; the sentence split breaks after "al.", so a marker there follows a name. Markers joined by "and"
// ("In contrast, [1] and [4] frame the problem as ...", Razaq run eba2ba51, issue #1342) are a subject too when a word
// other than a preposition or conjunction follows them; the theme subsections run the check as well. A marker after a
// conjunction that opens a clause (", and [12] reports", "whereas [3] finds") is a subject too: El-Attar run 3363621a's
// answer to RQ3 printed "and [12] reports" (issue #1361). The check is public for unit tests.
public static partial class ReviewWriter
{
    public static string MarkerSubjectRule(WritingProfile profile) =>
        $"Never make a marker the subject of a sentence or clause (\"[4] identifies X\", \"...; [7] demonstrates Y\"): put the marker after the claim it backs (\"X [4]\"), or after the {profile.Source} named by its kind (\"a case study [4] identifies X\"). " +
        $"Name a {profile.Source} once per clause: not \"a case study [4] identifies X [4]\" or \"Li et al. identify X [4]\".";

    private static readonly Regex OpeningMarkerSubject = new(
        @"^\s*(\[\d+(?:\s*[,–-]\s*\d+)*\])[ \t]+(\p{Ll}+)\b", RegexOptions.Compiled);
    private static readonly Regex ClauseMarkerSubject = new(
        @"(?:[;:]|(?<=[^\]\s]),|,[ \t]+(?:and|but|while|whereas|yet)|[ \t](?:while|whereas))[ \t]+(\[\d+(?:\s*[,–-]\s*\d+)*\])[ \t]+(?!(?:as|thus|this|its|plus|across|us|is)\b)(\p{Ll}+(?:s|ed))\b", RegexOptions.Compiled);

    private const string JoinedMarkers = @"(\[\d+(?:\s*[,–-]\s*\d+)*\](?:\s*,\s*\[\d+(?:\s*[,–-]\s*\d+)*\])*\s*,?\s+and\s+\[\d+(?:\s*[,–-]\s*\d+)*\])";
    private const string JoinedVerb = @"[ \t]+(?:also[ \t]+|both[ \t]+)?(?!(?:as|in|on|at|for|with|of|to|by|from|and|or|but|while|whereas|which|that|respectively|together|alone|each)\b)(\p{Ll}+)\b";
    private static readonly Regex OpeningJoinedSubject = new(@"^\s*" + JoinedMarkers + JoinedVerb, RegexOptions.Compiled);
    private static readonly Regex ClauseJoinedSubject = new(@"(?:[;:]|(?<=[^\]\s]),)[ \t]+" + JoinedMarkers + JoinedVerb, RegexOptions.Compiled);

    private static readonly Regex AbbreviationEnd = new(@"\b(?:al|e\.g|i\.e)\.$", RegexOptions.Compiled);

    public static string? MarkerSubjectProblem(string? text, string part, WritingProfile? profile = null)
    {
        string source = (profile ?? WritingProfile.Systematic).Source;
        var sentences = CitationSupportChecker.SplitSentences(text ?? "");
        for (int i = 0; i < sentences.Count; i++)
        {
            string sentence = sentences[i];
            bool afterName = i > 0 && AbbreviationEnd.IsMatch(sentences[i - 1]);
            var m = afterName ? Match.Empty : OpeningJoinedSubject.Match(sentence);
            if (!m.Success && !afterName) m = OpeningMarkerSubject.Match(sentence);
            if (!m.Success) m = ClauseJoinedSubject.Match(sentence);
            if (!m.Success) m = ClauseMarkerSubject.Match(sentence);
            if (!m.Success) continue;
            return $"{part}: \"{sentence.Trim()}\" makes the marker its subject (\"{m.Groups[1].Value} {m.Groups[2].Value}\"), so it reads as a fragment. " +
                   $"State the finding with the marker after it (\"X {m.Groups[1].Value}\"), or name the {source} by its kind (\"a case study {m.Groups[1].Value} shows X\"), in a full sentence.";
        }
        return null;
    }

    private static string? ClosingMarkerSubjectProblem(ClosingAnswer a, WritingProfile profile) =>
        new (string Part, string? Text)[] { ("the limitations", a.Limitations), ("the implications", a.Implications), ("the future research", a.FutureResearch), ("the conclusion", a.Conclusion) }
            .Concat((a.Answers ?? new()).Select<string, (string Part, string? Text)>((t, i) => ($"answer {i + 1}", t)))
            .Select(p => MarkerSubjectProblem(p.Text, p.Part, profile)).FirstOrDefault(p => p != null);

    public static string AnswerReviewsRule(ReviewEvidence evidence, WritingProfile profile)
    {
        if (evidence.SecondaryStudies.Count == 0) return "";
        bool one = evidence.SecondaryStudies.Count == 1;
        string list = string.Join(", ", evidence.SecondaryStudies.OrderBy(s => s.Key).Select(s => $"[{s.Key}] ({s.Value})"));
        return $" In the answers, name {list} as {(one ? "a review" : "reviews")} (\"an earlier systematic review [n] reports X\"), never as a framework, tool or primary {profile.Source}, " +
               $"and do not list the {profile.Sources} by kind (\"frameworks [5], case studies [4] and reviews [3] add X\"): state what the evidence shows, each marker after the claim it backs.";
    }
}
