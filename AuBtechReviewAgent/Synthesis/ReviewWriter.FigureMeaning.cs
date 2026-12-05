using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

/// <summary>
/// A figure keeps what it measures, and one source is one source (issue #1009). In run f1029d7e the theme said CP-WBFT
/// "achieves superior performance under extreme Byzantine conditions at an 85.7% fault rate", but the abstract cut it to
/// "consensus performance at an 85.7% fault rate", and the answer to RQ2 listed it beside productivity gains of 38%, as if
/// 85.7% were a result. It is the share of faulty nodes the consensus withstood. The same answer said "practice-based
/// reports describe real-world deployment" for one source. Both checks are soft: sent back, then kept with a note on file.
/// </summary>
public static partial class ReviewWriter
{
    private const string Percent = @"\d+(?:\.\d+)?\s*(?:\\?%|\s+per\s?cent)";

    // A percentage that names a condition, not a result: "at an 85.7% fault rate", "under a 30% load".
    private static readonly Regex ConditionFigure = new(
        @"\b(?:at|under)\s+(?:an?\s+|the\s+)?" + Percent + @"\s+[\p{L}-]+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    // A marker group: "[3]", "[1, 4]", "[2-5]".
    private static readonly Regex MarkerGroup = new(@"\[\d+(?:\s*[,–-]\s*\d+)*\]", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    // A plural that says several sources found something: "reports describe", "studies show".
    private static readonly Regex SourcePlural = new(
        @"\b(?:studies|reports|papers|articles|surveys|experiments|evaluations|trials|sources|reviews|publications)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    // "a review of 25 studies", "two reports", "one of the papers": the plural is counted or is inside a source, not the source itself.
    private static readonly Regex CountedBefore = new(
        @"\b(?:of|\d+|" + NumberWordPattern + @"|several|many|both)\s+(?:[\p{L}-]+\s+){0,2}$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    /// <summary>
    /// The first clause of <paramref name="text"/> whose only figure is a condition ("at an 85.7% fault rate"), with nothing
    /// measured beside it, or null. A clause is cut at a semicolon, a comma not inside a number, or a citation marker.
    /// Public for unit tests.
    /// </summary>
    public static string? ConditionOnlyClause(string? text)
    {
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
            foreach (var clause in Regex.Split(sentence, @";|,(?!\d)|\[[^\]]*\]", RegexOptions.None, TimeSpan.FromSeconds(1)))
            {
                if (ConditionFigure.Match(clause) is not { Success: true } condition) continue;
                string rest = clause.Remove(condition.Index, condition.Length);
                if (!AnyNumber.IsMatch(rest)) return clause.Trim().TrimEnd('.', '!', '?').Trim();
            }
        return null;
    }

    /// <summary>Why <paramref name="part"/> gives a figure that names a condition as if it were a result, or null.</summary>
    public static string? ConditionFigureProblem(string? text, string part) =>
        ConditionOnlyClause(text) is not { } clause ? null
            : $"in {part}, \"{clause}\" gives a figure that names a condition, not a result, so the reader cannot tell what was measured. " +
              "Say what was measured under that condition, as the theme does (for example \"withstood a fault rate of 85.7%\" or \"kept 90% accuracy at a 30% fault rate\").";

    /// <summary>
    /// The first clause of <paramref name="text"/> that names several sources with a plural ("reports describe") but cites
    /// one, or null. A counted plural ("a review of 25 studies", "two reports") is not one. Public for unit tests.
    /// </summary>
    public static string? PluralForOneSource(string? text)
    {
        foreach (var sentence in CitationSupportChecker.SplitSentences(text ?? ""))
        {
            int start = 0;
            foreach (Match marker in MarkerGroup.Matches(sentence))
            {
                string clause = sentence[start..marker.Index];
                start = marker.Index + marker.Length;
                if (ThematicSynthesis.CitedIn(marker.Value).Distinct().Count() != 1) continue;
                // Only the clause the marker closes: from the last semicolon or comma before it.
                int cut = Regex.Matches(clause, @";|,(?!\d)", RegexOptions.None, TimeSpan.FromSeconds(1)).Select(m => m.Index).DefaultIfEmpty(-1).Max();
                string own = cut < 0 ? clause : clause[(cut + 1)..];
                foreach (Match plural in SourcePlural.Matches(own))
                    if (!CountedBefore.IsMatch(own[..plural.Index])) return (own + marker.Value).Trim();
            }
        }
        return null;
    }

    /// <summary>Why <paramref name="part"/> names several sources for what one source found, or null.</summary>
    public static string? PluralOneSourceProblem(string? text, string part, WritingProfile profile) =>
        PluralForOneSource(text) is not { } clause ? null
            : $"in {part}, \"{clause}\" speaks of several {profile.Sources} but cites one. Name it as one {profile.Source} (for example \"one practice report describes ...\"), or cite every {profile.Source} the plural stands for.";

    /// <summary>The first of the two problems in any of the answers, or null.</summary>
    public static string? AnswerFigureProblem(IReadOnlyList<string>? answers, WritingProfile profile) =>
        (answers ?? new List<string>()).Select((t, i) => ConditionFigureProblem(t, $"answer {i + 1}") ?? PluralOneSourceProblem(t, $"answer {i + 1}", profile))
            .FirstOrDefault(p => p != null);
}
