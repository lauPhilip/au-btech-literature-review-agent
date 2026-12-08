using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// What the closing keeps when its last try still fails (issue #1008). In run f1029d7e one uncited conclusion sentence
// that named "practice-based reports" failed the attribution check on the last try, and the paper lost its conclusion,
// the limitations of the evidence, the implications and the directions for future research, three of which had nothing
// wrong with them. Now such a sentence is dropped in code on the last try, as the discussion has done since issue #936,
// with the same rule as the check (the limitations, the future research and the conclusion may name kinds of source);
// each drop is written to the notes, and a dropped sentence carries no citation, so no reference is lost. A part that
// still fails costs only that part: each of the limitations, the implications and the future research that fails on its
// own is replaced by a text, written in code, that says it could not be written. Each part is checked with the others
// standing in as a filler that names nothing, cites nothing and has no number, so one part's fault is never charged to
// another. When the conclusion or an answer fails, or the parts kept fail together, the paper goes without the closing,
// as before, and says so. A part left out is written again once, with the reason it failed (ReviewWriter.ClosingRetry.cs,
// #1192). The closing parts repeat no result figure (issue #452): the future research and the
// conclusion use none, and the others none that the answers, the discussion or an earlier part already gives.
public static partial class ReviewWriter
{
    public static string ClosingPartUnwrittenText(string name) =>
        $"The {name} could not be written: the language model's answer failed the checks in code on every try.";

    private static readonly System.Text.RegularExpressions.Regex UnwrittenPart =
        new(@"^The [a-z ]+ could not be written: the language model's answer failed the checks in code on every try\.$");

    public static bool IsUnwrittenPart(string? text) => UnwrittenPart.IsMatch(text?.Trim() ?? "");

    public static bool IsWrittenPart(string? text) => !string.IsNullOrWhiteSpace(text) && !IsUnwrittenPart(text);

    private const string Filler = "None.";

    private static void DropUncitedFromClosing(ClosingAnswer a, string facts, List<string> notes)
    {
        a.Limitations = DropUncitedAttribution(a.Limitations, facts, "the limitations", notes, designsAllowed: true);
        a.Implications = DropUncitedAttribution(a.Implications, facts, "the implications", notes);
        a.FutureResearch = DropUncitedAttribution(a.FutureResearch, facts, "the future research", notes, designsAllowed: true);
        a.Conclusion = DropUncitedAttribution(a.Conclusion, facts, "the conclusion", notes, designsAllowed: true);
        if (a.Answers != null) a.Answers = a.Answers.Select((t, i) => DropUncitedAttribution(t, facts, $"answer {i + 1}", notes)).ToList();
    }

    private static ClosingAnswer? KeepPassingParts(ClosingAnswer a, Func<ClosingAnswer, string?> hard, List<string> notes,
        List<(string Name, string Problem)>? failed = null)
    {
        ClosingAnswer With(string? limitations, string? implications, string? future, string? conclusion) => new()
        {
            Limitations = limitations, Implications = implications, FutureResearch = future, Conclusion = conclusion, Answers = a.Answers,
        };
        if (hard(With(Filler, Filler, Filler, a.Conclusion)) is { } core)
        {
            notes.Add($"The closing parts were not kept: the conclusion or an answer still failed its checks on the last try: {core}");
            return null;
        }
        string? Fails(string? limitations, string? implications, string? future) => hard(With(limitations, implications, future, a.Conclusion));
        var problems = new (string Name, string? Problem)[]
        {
            ("limitations of the evidence", Fails(a.Limitations, Filler, Filler)),
            ("implications", Fails(Filler, a.Implications, Filler)),
            ("directions for future research", Fails(Filler, Filler, a.FutureResearch)),
        };
        bool Kept(int i) => problems[i].Problem == null;
        if (hard(With(Kept(0) ? a.Limitations : Filler, Kept(1) ? a.Implications : Filler, Kept(2) ? a.FutureResearch : Filler, a.Conclusion)) is { } together)
        {
            notes.Add($"The closing parts were not kept: the parts that pass on their own still failed together on the last try: {together}");
            return null;
        }
        foreach (var (name, problem) in problems.Where(p => p.Problem != null))
        {
            notes.Add($"The {name} failed its checks on the last try and was left out; the paper says so in its place: {problem}");
            failed?.Add((name, problem!));
        }
        string Or(int i, string? text) => Kept(i) ? text! : ClosingPartUnwrittenText(problems[i].Name);
        return new ClosingAnswer
        {
            Limitations = Or(0, a.Limitations), Implications = Or(1, a.Implications), FutureResearch = Or(2, a.FutureResearch),
            FutureResearchPoints = Kept(2) ? a.FutureResearchPoints : null, Conclusion = a.Conclusion, Answers = a.Answers,
        };
    }

    private static string? ClosingFigureProblem(ClosingAnswer a, IReadOnlyList<SynthesisSection> sections, string discussion, IReadOnlyList<string>? given, string facts)
    {
        var parts = (a.Answers ?? new()).Select((t, i) => ($"answer {i + 1}", t ?? "")).ToList();
        parts.AddRange(new[] { ("the limitations", a.Limitations ?? ""), ("the implications", a.Implications ?? ""), ("the future research", a.FutureResearch ?? ""), ("the conclusion", a.Conclusion ?? "") });
        return FigurePlacementProblem(string.Join("\n\n", sections.Select(x => x.Text)), facts, parts,
            (given ?? Array.Empty<string>()).Append(discussion), new[] { "the future research", "the conclusion" });
    }

    private static string? ClosingLoadProblem(ClosingAnswer a) =>
        new (string Part, string? Text)[] { ("limitations", a.Limitations), ("implications", a.Implications), ("futureResearch", a.FutureResearch), ("conclusion", a.Conclusion) }
            .Concat((a.Answers ?? new()).Select<string, (string Part, string? Text)>((t, i) => ($"answer {i + 1}", t)))
            .Select(p => CitationLoadProblem(p.Item2, part: p.Item1)).FirstOrDefault(p => p != null);
}
