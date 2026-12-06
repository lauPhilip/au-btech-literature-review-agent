using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A theme sentence that says an earlier theme's sentence again nearly word for word (issue #967). In run b0ead76c the
// second theme's second sentence repeated the first theme's first sentence almost exactly. The revision of repeated
// claims (RevisitRepeatsAsync) asks the model to rewrite such a sentence; one that is still there afterwards, and cites
// nothing the earlier sentence does not, is left out in code, so no citation is lost, and every decision is written to
// the theme's coverage. The test is narrow on purpose: at least a set share of the sentence's content words must be the
// earlier sentence's, so a sentence that adds something of its own stays, and it needs a minimum number of content
// words, so a short pointer ("as noted above") never counts. Sentences of the same subsection are left to the theme's
// own checks, and a subsection made only of repeats is kept whole: a theme is never emptied in code. The checks are
// public for unit tests.
public static partial class ReviewWriter
{
    public const double VerbatimShare = 0.8;

    public const int VerbatimMinWords = 6;

    private static readonly Regex CitationMarker = new(@"\[\s*\d+(?:\s*[,–-]\s*\d+)*\s*\]", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static HashSet<string> VerbatimWords(string sentence) =>
        Regex.Matches(CitationMarker.Replace(sentence, " ").ToLowerInvariant(), @"[\p{L}\d]{3,}")
            .Select(m => m.Value).Where(w => !RepeatIgnoredWords.Contains(w) && w is not ("the" or "and" or "for" or "are" or "was" or "its")).ToHashSet();

    public static bool IsNearVerbatim(string sentence, string earlier)
    {
        var own = VerbatimWords(sentence);
        if (own.Count < VerbatimMinWords) return false;
        var before = VerbatimWords(earlier);
        return own.Count(before.Contains) >= own.Count * VerbatimShare;
    }

    public static IReadOnlyList<(string Field, string Sentence, string Earlier, string EarlierHeading)> NearVerbatimRepeats(IReadOnlyList<SynthesisSection> sections)
    {
        var repeats = new List<(string, string, string, string)>();
        var earlier = new List<(string Sentence, string Heading)>();
        foreach (var section in sections)
        {
            var own = CitationSupportChecker.SplitSentences(section.Text);
            foreach (var sentence in own)
                if (earlier.FirstOrDefault(e => IsNearVerbatim(sentence, e.Sentence)) is { Sentence: { } match, Heading: { } heading })
                    repeats.Add((section.Field, sentence, match, heading));
            earlier.AddRange(own.Select(s => (s, section.Heading)));
        }
        return repeats;
    }

    public static void DropNearVerbatimRepeats(List<SynthesisSection> sections, List<ThemeCoverage> coverage)
    {
        foreach (var group in NearVerbatimRepeats(sections).GroupBy(r => r.Field))
        {
            var section = sections.First(x => x.Field == group.Key);
            var notes = new List<string>();
            var droppable = group.Where(r => ThematicSynthesis.CitedIn(r.Sentence).All(ThematicSynthesis.CitedIn(r.Earlier).Contains)).ToList();
            if (droppable.Select(d => d.Sentence).Distinct().Count() >= CitationSupportChecker.SplitSentences(section.Text).Count) droppable.Clear();
            foreach (var kept in group.Except(droppable))
                notes.Add($"A sentence that repeats one under \"{kept.EarlierHeading}\" nearly word for word was kept, because it cites a source the earlier one does not: \"{kept.Sentence.Trim()}\"");
            if (droppable.Count > 0)
                section.Text = WithoutSentences(section.Text, s => droppable.Any(d => d.Sentence == s),
                    s => notes.Add($"A sentence that repeated one under \"{droppable.First(d => d.Sentence == s).EarlierHeading}\" nearly word for word was left out in code; it cited nothing the earlier one does not, so no citation was lost: \"{s.Trim()}\""),
                    (_, next) => notes.Add(OrphanNote($"the theme \"{section.Heading}\"", next)));
            if (coverage.FirstOrDefault(c => c.Field == group.Key) is { } themeCoverage) (themeCoverage.WritingNotes ??= new()).AddRange(notes);
        }
    }
}
