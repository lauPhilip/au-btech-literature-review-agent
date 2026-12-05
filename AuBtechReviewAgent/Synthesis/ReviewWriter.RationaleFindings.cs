using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

/// <summary>
/// The rationale states the problem and the gap, not the review's own results (issue #987). Run 63e454a5's rationale
/// opened "Software frameworks for agentic AI embed safety through layered separation ... [aluri2025agentic,
/// jadhav2026autonomous]", a theme's finding, so a reader met the answer before the method. Whether a sentence gives
/// context or a finding cannot be told from its words alone, so the check is narrow: it sends back a rationale sentence
/// that restates a sentence of the themes nearly word for word, which is the fault the run showed. It is soft.
/// </summary>
public static partial class ReviewWriter
{
    /// <summary>A rationale sentence restates a theme sentence when they share at least this many content words besides the subject's.</summary>
    public const int RationaleRestateMinShared = 4;

    /// <summary>... and those shared words are at least this share of the rationale sentence's content words.</summary>
    public const double RationaleRestateShare = 0.6;

    // Words every sentence of a review may use; they say nothing of a finding.
    private static readonly HashSet<string> RestateStopStems = new(StringComparer.Ordinal)
    {
        "throu", "betwe", "using", "based", "other", "their", "these", "those", "there", "where", "which", "while", "withi", "about",
        "acros", "among", "studi", "study", "revie", "resea", "evide", "sourc", "found", "repor", "descr", "propo",
    };

    /// <summary>The content stems of a sentence that are neither the subject's (<paramref name="subject"/>) nor common.</summary>
    private static HashSet<string> ClaimStems(string sentence, HashSet<string> subject) =>
        ContentStems(System.Text.RegularExpressions.Regex.Replace(sentence, @"\[[^\]]*\]", ""))
            .Where(s => !subject.Contains(s) && !RestateStopStems.Contains(s)).ToHashSet();

    /// <summary>
    /// Why the rationale restates the results, or null: its first sentence that shares at least
    /// <see cref="RationaleRestateMinShared"/> content words, and at least <see cref="RationaleRestateShare"/> of its own,
    /// with one sentence of the theme <paramref name="sections"/>. Words of the <paramref name="subject"/> (the objective,
    /// the topic and the questions) do not count, since every sentence of the review shares them. Public for unit tests.
    /// </summary>
    public static string? RationaleFindingProblem(string? rationale, IReadOnlyList<SynthesisSection> sections, string subject, WritingProfile? profile = null)
    {
        profile ??= WritingProfile.Systematic;
        var subjectStems = ContentStems(subject);
        var results = sections.SelectMany(x => CitationSupportChecker.SplitSentences(x.Text ?? ""))
            .Select(t => (Sentence: t.Trim(), Stems: ClaimStems(t, subjectStems))).Where(t => t.Stems.Count > 0).ToList();
        foreach (var sentence in CitationSupportChecker.SplitSentences(rationale ?? "").Select(s => s.Trim()))
        {
            var own = ClaimStems(sentence, subjectStems);
            if (own.Count == 0) continue;
            foreach (var (theme, stems) in results)
            {
                int shared = own.Count(stems.Contains);
                if (shared >= RationaleRestateMinShared && shared >= RationaleRestateShare * own.Count)
                    return $"the rationale sentence \"{sentence}\" restates a finding of the results (\"{theme}\"). The rationale comes before the method: state the problem, its setting and the gap, " +
                           $"and cite a {profile.Source} only for the context it gives, never for what the {profile.Sources} found about the research questions.";
            }
        }
        return null;
    }
}
