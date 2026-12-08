using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Two faults of the discussion in run eba2ba51 (issue #1337). It said "The certainty behind each of the four answers is
// rated low." while one answer was rated very low, a page after the code-written sentence that gave both levels. A
// sentence that speaks of each, every, all or both of the answers (or questions) and names a certainty level is checked
// against the rated levels: when it names one level and the answers have another, or leaves a rated level out, it is sent
// back once with the true levels, and an uncited sentence that still does after the last try is dropped in code with a
// note. A cited sentence is kept with a note, so no citation is lost. The same discussion also said "The evidence base
// comprises 12 sources, of which 2 are not empirical." twice, word for word; a later sentence that is exactly an earlier
// one (markers included, so it cites nothing the first does not) and has at least ExactRepeatMinWords words is left out in
// code with a note. The checks are public for unit tests.
public static partial class ReviewWriter
{
    public const int ExactRepeatMinWords = 5;

    private static readonly Regex EveryAnswerNamed = new(
        @"\b(?:each|every|all|both)\s+(?:of\s+)?(?:the\s+|its\s+|our\s+)?(?:\w+\s+)?(?:answers?|research\s+questions?|questions?)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex CertaintyMentioned = new(@"\b(?:certainty|certain|rated)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex LevelNamed = new(@"\b(?:very\s+low|low|moderate|high)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static string LevelKey(string s) => Regex.Replace(s.Trim().ToLowerInvariant(), @"\s+", " ");

    private static List<string> RatedLevels(IReadOnlyList<AnswerCertainty>? certainty) =>
        (certainty ?? Array.Empty<AnswerCertainty>()).Where(c => !string.IsNullOrWhiteSpace(c.Level)).Select(c => LevelKey(c.Level!)).Distinct().ToList();

    public static string? OneLevelForAllSentence(string? text, IReadOnlyList<AnswerCertainty>? certainty)
    {
        var rated = RatedLevels(certainty);
        if (rated.Count == 0) return null;
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? "").Select(s => s.Trim()))
        {
            if (!EveryAnswerNamed.IsMatch(sentence) || !CertaintyMentioned.IsMatch(sentence)) continue;
            var named = LevelNamed.Matches(sentence).Select(m => LevelKey(m.Value)).Distinct().ToList();
            if (named.Count == 0) continue;
            if (rated.Any(r => !named.Contains(r)) || (named.Count == 1 && rated.Count == 1 && named[0] != rated[0])) return sentence;
        }
        return null;
    }

    private static string RatedLevelsText(IReadOnlyList<AnswerCertainty>? certainty) =>
        string.Join("; ", (certainty ?? Array.Empty<AnswerCertainty>()).Where(c => !string.IsNullOrWhiteSpace(c.Level)).Select(c => $"{c.Question} {LevelKey(c.Level!)}"));

    public static string? OneLevelForAllProblem(string? text, IReadOnlyList<AnswerCertainty>? certainty, string part) =>
        OneLevelForAllSentence(text, certainty) is { } sentence
            ? $"{part}: \"{sentence}\" gives the answers a certainty level they do not all have. The answers are rated {RatedLevelsText(certainty)}; name each level as rated, or leave the levels to the certainty table."
            : null;

    public static string DropOneLevelForAll(string? text, IReadOnlyList<AnswerCertainty>? certainty, string part, List<string> notes)
    {
        if (OneLevelForAllSentence(text, certainty) is { } cited && ThematicSynthesis.CitedIn(cited).Count > 0)
            notes.Add($"In {part}, a cited sentence was kept although it gives the answers a certainty level they do not all have ({RatedLevelsText(certainty)}): \"{cited}\"");
        return WithoutSentences(text, s => ThematicSynthesis.CitedIn(s).Count == 0 && OneLevelForAllSentence(s, certainty) != null,
            s => notes.Add($"In {part}, an uncited sentence that gave the answers a certainty level they do not all have ({RatedLevelsText(certainty)}) was dropped in code: \"{s.Trim()}\""),
            (_, next) => notes.Add(OrphanNote(part, next)));
    }

    public static string DropExactRepeats(string? text, string part, List<string> notes)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var paragraphs = Regex.Split((text ?? "").Trim(), @"\n\s*\n").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        var kept = new List<string>();
        bool any = false;
        foreach (var paragraph in paragraphs)
        {
            var sentences = CitationSupportChecker.SplitSentences(paragraph).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
            var keep = new List<string>();
            foreach (var sentence in sentences)
            {
                string key = Regex.Replace(sentence, @"\s+", " ");
                bool repeat = !seen.Add(key) && Regex.Matches(sentence, @"[\p{L}\d]+").Count >= ExactRepeatMinWords;
                if (!repeat) { keep.Add(sentence); continue; }
                any = true;
                notes.Add($"In {part}, a sentence that repeated an earlier one word for word was left out in code; it cites nothing the earlier one does not: \"{sentence}\"");
            }
            if (keep.Count == sentences.Count) kept.Add(paragraph);
            else if (keep.Count > 0) kept.Add(string.Join(" ", keep));
        }
        return any ? string.Join("\n\n", kept) : text ?? "";
    }
}
