using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The last line of the rule on references per sentence for the discussion and the closing (issue #742). Run 866a897b
// lost its discussion and conclusion because every try had one sentence over the rule: "Workflow-level safeguards
// confine unsafe behavior [2, 12, 9], and orchestration-based redundancy addresses fault tolerance [16]." The rule is a
// soft check there, and a sentence still over it on the last try is split in code at its clauses, so the reader never
// loses a section to a citation count. A clause boundary is "; " or ", and", ", but", ", while", ", whereas" right
// after a marker, with or without the comma; neighbouring clauses are joined back where the rule allows, so the split
// is as small as it can be, and a clause that opens with "but", "while" or "whereas" becomes a sentence that opens with
// "By contrast,", unless the sentence splits into two or more such pieces: then none opens with it, since the pieces
// cannot all contrast with the one before them (issue #1438, Tasarsu run 8ae1e09d printed two "By contrast" sentences
// in a row, and the first was no contrast at all). Nothing else changes: no marker is dropped, moved or added. A sentence that cannot be split that way
// (one clause cites too many, or a part has no words besides its markers, as in a list of markers) is left as it is.
// The ", and" before the last item of a list ("costs [1], habits [2], and range [3], with ...") is not a clause
// boundary: split there, the last item became a sentence without a verb (issue #1302, Kozak run 233c16bb).
// Each split and each sentence left over the rule is written to the notes, for the run's files. A theme's subsection
// is checked the same way on its last try, but a sentence that cannot be split is left out rather than kept (#1299):
// in Tasarsu run 368c1e4c a 33-study theme was lost because its last two tries each had one sentence citing 8 and 4.
public static partial class ReviewWriter
{
    private static readonly Regex ClauseAfterMarker = new(
        @"(?<=\])(?:[ \t]*;[ \t]+|,?[ \t]+(?<link>and|but|while|whereas)[ \t]+)", RegexOptions.Compiled);

    public static string SplitOverCited(string? text, string part, List<string> notes, bool dropUnsplit = false)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        var result = new StringBuilder(text.Length);
        int copied = 0;
        foreach (var (sentence, references) in OverCitedSentences(text))
        {
            int at = text.IndexOf(sentence, copied, StringComparison.Ordinal);
            if (at < 0) continue;
            if (SplitAtClauses(sentence) is { } split)
            {
                result.Append(text, copied, at - copied).Append(split);
                copied = at + sentence.Length;
                notes.Add($"In {part}, a sentence that cited {references.Count} references was split in code at its clauses: \"{sentence}\" became \"{split}\"");
            }
            else if (dropUnsplit)
            {
                result.Append(text, copied, at - copied);
                copied = at + sentence.Length;
                while (copied < text.Length && text[copied] == ' ') copied++;
                notes.Add($"In {part}, a sentence still cites {references.Count} references after every try, and it could not be split at its clauses, so it was left out: \"{sentence}\"");
            }
            else
                notes.Add($"In {part}, a sentence still cites {references.Count} references after every try, and it could not be split at its clauses, so it was kept: \"{sentence}\"");
        }
        return result.Append(text, copied, text.Length - copied).ToString();
    }

    private static string? SplitAtClauses(string sentence)
    {
        var cuts = ClauseAfterMarker.Matches(sentence).Cast<Match>().ToList();
        if (cuts.Count == 0) return null;
        var parts = new List<(string Text, string? Link)>();
        int start = 0;
        string? link = null;
        foreach (var cut in cuts)
        {
            if (cut.Groups["link"].Value.Equals("and", StringComparison.OrdinalIgnoreCase) && ListItem.IsMatch(sentence[start..cut.Index])) continue;
            parts.Add((sentence[start..cut.Index], link));
            link = cut.Groups["link"].Success ? cut.Groups["link"].Value.ToLowerInvariant() : null;
            start = cut.Index + cut.Length;
        }
        parts.Add((sentence[start..], link));

        var merged = new List<(string Text, string? Link)> { parts[0] };
        for (int i = 1; i < parts.Count; i++)
        {
            var last = merged[^1];
            string joined = last.Text + Joiner(parts[i].Link) + parts[i].Text;
            if (CitationSupportChecker.ReferencesIn(joined).Count <= MaxReferencesPerSentence) merged[^1] = (joined, last.Link);
            else merged.Add(parts[i]);
        }
        if (merged.Count < 2) return null;
        if (merged.Any(p => CitationSupportChecker.ReferencesIn(p.Text).Count > MaxReferencesPerSentence || !HasOwnWords(p.Text))) return null;

        string end = Regex.Match(sentence.TrimEnd(), @"[.!?]$").Value;
        bool Contrast((string Text, string? Link) p) => p.Link is "but" or "while" or "whereas";
        bool oneContrast = merged.Skip(1).Count(Contrast) == 1;
        var sentences = merged.Select((p, i) =>
        {
            string body = p.Text.Trim();
            if (i < merged.Count - 1) body = body.TrimEnd(',', ' ') + ".";
            if (i == 0) return body;
            return oneContrast && Contrast(p) ? "By contrast, " + body : Capitalised(body);
        }).ToList();
        string joinedSentences = string.Join(" ", sentences);
        return end.Length > 0 && !joinedSentences.EndsWith(end, StringComparison.Ordinal) ? joinedSentences + end : joinedSentences;
    }

    private static readonly Regex ListItem = new(@"\],[ \t]+(?!(?:and|but|while|whereas)\b)\p{L}", RegexOptions.Compiled);

    private static string Joiner(string? link) => link == null ? "; " : $", {link} ";

    private static bool HasOwnWords(string clause) => Regex.Matches(Regex.Replace(clause, @"\[[^\]]*\]", ""), @"\p{L}{3,}").Count >= 2;

    private static string Capitalised(string s) => s.Length > 0 && char.IsLower(s[0]) ? char.ToUpperInvariant(s[0]) + s[1..] : s;
}
