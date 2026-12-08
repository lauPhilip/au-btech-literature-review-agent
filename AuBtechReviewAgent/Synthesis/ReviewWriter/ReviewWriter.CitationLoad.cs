using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// How many references one sentence may cite (Lau, 25 November 2026). The multivocal run 50e9a8e3 had 19 markers with
// ten or more sources and one with 36: a reader cannot tell which source says what, and the citation check cannot judge
// such a claim. A sentence cites at most MaxReferencesPerSentence references across all its markers, ideally one or
// two. The rule is in every writing prompt, which names the number code checks, and is checked in code on every written
// section; a sentence that breaks it sends the answer back on the usual retry path, and the citation repair never adds
// a reference. Every sentence that breaks the rule is named (issue #742): with only the first named, a discussion with
// three such sentences was never under the rule within its tries. A sentence a revision kept word for word from the
// text it started from is not held against it. Every send-back carries the same words and is written to the run's
// writing notes, so how often the rule sent an answer back is on file. Text written in code that lists references by
// design (the methods' notes on studies not shown, the coverage line on the studies not cited, the count tables) is not
// a claim and is not under the rule.
//
// The soft guard adds soft checks to a hard validator: a hard problem always sends the answer back, and soft problems
// share one budget of send-backs, each written to the notes, after which an answer whose soft problem is left is kept
// with a note that says so. Guards nested one in another each had their own budget, so together they could send an
// answer back more often than the call has tries, and a soft problem alone then failed the step: a discussion with
// figure, retelling and agreement send-backs was lost on its third try, with the answers it carries. A soft problem on
// the call's last try is never sent back either (issue #942): in run 07eda61c hard problems took the first two tries,
// the soft send-backs the last two, and the discussion was lost to the last one, which had no try left to repair it.
public static partial class ReviewWriter
{
    public const int MaxReferencesPerSentence = 3;

    private const string LoadMark = "a sentence cites at most";

    internal const string LoadSendBack = "citing too many references in one sentence";

    public static string CitationLoadRule(WritingProfile profile) =>
        $"A sentence cites at most {MaxReferencesPerSentence} {profile.Sources} in all its markers together, and ideally one or two. " +
        $"Where more {profile.Sources} report the same thing, cite the one to {MaxReferencesPerSentence} whose evidence is strongest or most direct; " +
        $"say how many others agree only when the facts you are given count them, and otherwise cite only those. Code sends back a sentence that cites more than {MaxReferencesPerSentence}.";

    public static IReadOnlyList<(string Sentence, IReadOnlyList<int> References)> OverCitedSentences(string? text) =>
        CitationSupportChecker.SplitSentences(text ?? "")
            .Select(s => (Sentence: s, References: CitationSupportChecker.ReferencesIn(s)))
            .Where(s => s.References.Count > MaxReferencesPerSentence)
            .ToList();

    public static string? CitationLoadProblem(string? text, string? before = null, string? part = null)
    {
        var existing = before == null ? new HashSet<string>() : OverCitedSentences(before).Select(s => s.Sentence).ToHashSet(StringComparer.Ordinal);
        var over = OverCitedSentences(text).Where(s => !existing.Contains(s.Sentence)).ToList();
        if (over.Count == 0) return null;
        static string Shown(string s) => s.Length <= 160 ? s : s[..157] + "...";
        var (sentence, references) = over[0];
        string others = over.Count == 1 ? "" : $" {over.Count} sentences break this rule; the others are " +
            string.Join("; ", over.Skip(1).Select(o => $"\"{Shown(o.Sentence)}\" ({o.References.Count} references)")) + ".";
        return $"{(part == null ? "" : part + ": ")}the sentence \"{Shown(sentence)}\" cites {references.Count} references ({string.Join(", ", references.Select(r => $"[{r}]"))}); " +
               $"{LoadMark} {MaxReferencesPerSentence}, ideally one or two. Keep the most direct one to {MaxReferencesPerSentence}, or split the claim into sentences that each cite one or two." + others;
    }

    public static string? CitationLoadSendBack(string? text, string step, Action<string>? note, string? before = null, string? part = null)
    {
        var problem = CitationLoadProblem(text, before, part);
        if (problem != null) note?.Invoke($"The {step} was sent back for citing too many references in one sentence: {problem}");
        return problem;
    }

    private static string? Noted(string? problem, string step, Action<string>? note)
    {
        if (problem != null && problem.Contains(LoadMark, StringComparison.Ordinal))
            note?.Invoke($"The {step} was sent back for citing too many references in one sentence: {problem}");
        return problem;
    }

    public static TryValidator<T> WithSoftGuard<T>(Func<T, string?> hard, Func<T, string?> soft, string step, string what, Action<string>? note, int sendBacks = 2) =>
        WithSoftGuards(hard, step, note, sendBacks, (soft, what));

    public static TryValidator<T> WithSoftGuards<T>(Func<T, string?> hard, string step, Action<string>? note, int sendBacks,
        params (Func<T, string?> Check, string What)[] soft) =>
        WithSoftGuards<T>((answer, _) => hard(answer), step, note, sendBacks, soft);

    public static TryValidator<T> WithSoftGuards<T>(TryValidator<T> hard, string step, Action<string>? note, int sendBacks,
        params (Func<T, string?> Check, string What)[] soft)
    {
        int sentBack = 0;
        return (answer, lastTry) =>
        {
            if (hard(answer, lastTry) is { } problem) return problem;
            foreach (var (check, what) in soft)
            {
                if (check(answer) is not { } softProblem) continue;
                if (lastTry)
                {
                    note?.Invoke($"The {step} was kept on its last try with {what}: {softProblem}");
                    continue;
                }
                if (sentBack < sendBacks)
                {
                    sentBack++;
                    note?.Invoke($"The {step} was sent back for {what} ({sentBack} of {sendBacks}): {softProblem}");
                    return softProblem;
                }
                note?.Invoke($"The {step} was kept after {sendBacks} send-backs with {what}: {softProblem}");
            }
            return null;
        };
    }
}
