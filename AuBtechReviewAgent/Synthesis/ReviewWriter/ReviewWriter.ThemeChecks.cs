using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Checks on a theme subsection's own sentences (issues #945 and #946, run 07eda61c). The theme "Safety and
// Fault-Tolerance Mechanisms" ended on two sentences that said one gap twice for the same study ("... identifies a
// design gap in combining local-first deployment with enterprise-grade security [4]. The remaining gap is that no
// framework pairs local-first deployment with enterprise-grade security ... [4]."), and the theme "Evaluation Methods
// and Evidence" wrote "Real-tool risk profiles are reported by [5], and test coverage improvements are reported by
// [3]", which names no finding. Both checks are soft in the theme call and share its budget, so no theme is lost to
// them.
//
// A finding is said once (issue #945): a sentence repeats the one just before it in the same paragraph when it cites
// exactly the same sources, adds no figure that sentence lacks (a new figure is a new finding), and either tells its
// finding again (RetoldSources) or repeats a run of RepeatedRunWords of its words, markers left out. The empty-report
// check is widened to a sentence that only says who reported what, before the marker ("reported by [5]", "described in
// one study [3]"), and so uses its markers as nouns (issue #946); a sentence with a figure, or a clause that says what
// was found, still passes.
//
// A pointer to another theme ("... is reported under limitations of existing diagnostic approaches [9].") is allowed only
// when that theme reports the finding, read in code as the theme holding one of the sentence's studies, and only when it
// names its finding rather than opening on "Its" or "Their" (issues #1149 and #1190). It never carries a result figure,
// which belongs where its finding is stated ("The 87.7% ... is detailed under ...", #1149). In the benchmark runs of 7
// December 2026 a third of the pointers named a theme without the study, and some named no theme at all. A theme name is
// matched on its words (first five letters), so a shortened name ("under AI integration") still finds its theme; a
// phrase after "under" that matches no theme ("under laboratory conditions") is no pointer, but one after "in the theme"
// or "in the section" is. The checks are public for unit tests.
//
// A theme that cannot be written is marked so in its coverage, with its studies not cited, and each try that was sent
// back is noted with its problem, then the reason it was given up (issue #1357). In El-Attar run 3363621a three themes
// were lost and the codebook held no note for them.
public static partial class ReviewWriter
{
    public static void MarkUnwritten(ThemeCoverage coverage, EvidenceTheme theme, IReadOnlyList<string> rejected, string reason)
    {
        var notes = coverage.WritingNotes ??= new();
        notes.AddRange(rejected.Select((p, i) => $"Try {i + 1} of the subsection was sent back: {p}"));
        notes.Add($"The subsection could not be written: {reason}");
        coverage.FillPass = ThematicSynthesis.UnwrittenTheme;
        coverage.NotCited = theme.Sources.ToList();
    }

    public static string SayItOnceRule(WritingProfile profile) =>
        $"Say each finding once: never follow a sentence with one that says it again for the same {profile.Source} in other words " +
        $"(\"[4] identifies a gap in combining X with Y. The remaining gap is that no framework combines X with Y [4].\"); give what the second sentence adds, or leave it out.";

    public const int RepeatedRunWords = 6;

    private static readonly Regex AnyNumber = new(@"\d+(?:[.,]\d+)?", RegexOptions.Compiled);

    public static string? RepeatedNeighbourProblem(string? text, string part)
    {
        foreach (var paragraph in Regex.Split((text ?? "").Trim(), @"\n\s*\n"))
        {
            var sentences = CitationSupportChecker.SplitSentences(paragraph);
            for (int i = 1; i < sentences.Count; i++)
            {
                string earlier = sentences[i - 1], later = sentences[i];
                var refs = CitationSupportChecker.ReferencesIn(later);
                var earlierRefs = CitationSupportChecker.ReferencesIn(earlier);
                if (refs.Count == 0 || !refs.ToHashSet().SetEquals(earlierRefs)) continue;
                var earlierFigures = AnyNumber.Matches(Marker.Replace(earlier, "")).Select(m => m.Value).ToHashSet();
                if (AnyNumber.Matches(Marker.Replace(later, "")).Any(m => !earlierFigures.Contains(m.Value))) continue;
                if (RetoldSources(later, new[] { (earlier, earlierRefs) }).Count > 0 || LongestSharedRun(earlier, later) >= RepeatedRunWords)
                    return $"{part}: \"{later.Trim()}\" says again what the sentence before it says for the same {(refs.Count == 1 ? "source" : "sources")} (\"{earlier.Trim()}\"). " +
                           "Say the finding once: give what the second sentence adds, or leave it out.";
            }
        }
        return null;
    }

    private static int LongestSharedRun(string a, string b)
    {
        static string[] Words(string s) => Regex.Matches(Marker.Replace(s, " ").ToLowerInvariant(), @"[\p{L}\d]+").Select(m => m.Value).ToArray();
        var x = Words(a);
        var y = Words(b);
        int best = 0;
        var run = new int[y.Length + 1];
        for (int i = 1; i <= x.Length; i++)
            for (int j = y.Length; j >= 1; j--)
            {
                run[j] = x[i - 1] == y[j - 1] ? run[j - 1] + 1 : 0;
                best = Math.Max(best, run[j]);
            }
        return best;
    }

    private static readonly Regex ByWhom = new(
        @"\s+(?:by|in)\s+(?:(?:one|a|another|the|two|three|several)\s+)?(?:(?:other\s+)?(?:studies|study|sources?|papers?|reviews?)\s*)?(?=\[\s*\d)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string? EmptyReportedByProblem(string? text, string part)
    {
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
            if (EmptyReportedProblem(ByWhom.Replace(sentence, " "), part) != null)
                return $"{part}: \"{sentence.Trim()}\" says only that something is reported or described, or who reported it. Say what each source found or what it means, with the finding and its figures, or leave the sentence out.";
        return null;
    }

    private static readonly Regex PointerPhrase = new(
        @"\b(?:is|are|was|were)\s+(?:also\s+|further\s+)?(?:reported|described|detailed|discussed|covered|addressed|examined|treated|given|set\s+out)\s+" +
        @"(?:under|in\s+the\s+(?<explicit>theme|section|subsection)s?\s+(?:on|of|about)?)\s*(?:the\s+theme\s+(?:on\s+|of\s+)?)?(?<name>[^\[.;:,()]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex VagueOpening = new(@"^\s*(?<word>its|their|this|these|that|those|it|they)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly HashSet<string> NameFillers = new(StringComparer.OrdinalIgnoreCase) { "and", "of", "the", "for", "in", "on", "with", "to", "a", "an" };

    private static HashSet<string> NameStems(string name) =>
        Regex.Matches(name.ToLowerInvariant(), @"[\p{L}\d]+").Select(m => m.Value).Where(w => !NameFillers.Contains(w))
            .Select(w => w.Length > 5 ? w[..5] : w).ToHashSet();

    private static bool NamesTheme(string named, string theme)
    {
        var said = NameStems(named);
        var full = NameStems(theme);
        int shared = said.Count(full.Contains);
        return said.Count > 0 && shared >= Math.Min(2, full.Count) && (shared * 5 >= said.Count * 3 || shared * 5 >= full.Count * 3);
    }

    public static string? PointerProblem(string? text, string part, IReadOnlyList<(string Name, IReadOnlyCollection<int> Sources)> otherThemes)
    {
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? "").Select(s => s.Trim()))
        {
            var pointer = PointerPhrase.Match(sentence);
            if (!pointer.Success) continue;
            string named = pointer.Groups["name"].Value.Trim();
            var target = otherThemes.Where(t => NamesTheme(named, t.Name)).OrderByDescending(t => NameStems(named).Count(NameStems(t.Name).Contains)).FirstOrDefault();
            if (target.Name == null)
            {
                if (pointer.Groups["explicit"].Success)
                    return $"{part}: \"{sentence}\" points to \"{named}\", which is not one of the other themes ({string.Join("; ", otherThemes.Select(t => ThemeNameInText(t.Name)))}). State the finding here, or leave the sentence out.";
                continue;
            }
            if (VagueOpening.Match(sentence) is { Success: true } vague)
                return $"{part}: \"{sentence}\" points to {ThemeNameInText(target.Name)} but opens on \"{vague.Groups["word"].Value}\", so a reader cannot tell which finding it means. Name the finding, or leave the pointer out.";
            var refs = CitationSupportChecker.ReferencesIn(sentence);
            if (!refs.Any(target.Sources.Contains))
                return $"{part}: \"{sentence}\" points to {ThemeNameInText(target.Name)}, which does not report {(refs.Count == 0 ? "this finding" : string.Join(", ", refs.Select(r => $"[{r}]")))}. " +
                       "Point to a theme only for a finding it reports. Otherwise state the finding here, without a figure another theme already gives, or leave the sentence out.";
            if (ResultFigures(sentence).OrderBy(f => f, StringComparer.Ordinal).FirstOrDefault() is { } figure)
                return $"{part}: \"{sentence}\" gives the figure {figure} and points to {ThemeNameInText(target.Name)} for it. A figure is given once, where its finding is stated, so state the finding here without the figure, or leave the sentence out.";
        }
        return null;
    }
}
