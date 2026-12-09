using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A discussion reading that names a connection without saying what it is (issue #1469, second point). In the Razaq
// benchmark run 3d91b732 the general interpretation read as a list of "X was reported [n]" sentences joined by
// "This complements the other themes." and "The themes measure different outcomes.": the rule that a finding ends with
// its citation and the review's own reading cites nothing had pushed the model into the shortest safe sentences, and a
// reader saw no argument. An empty connection, an uncited sentence of at most eight words that opens on a pointer or on
// "the themes", "the findings" or "the results" and only says they complement each other, are related, or measure,
// address or cover different things, is sent back once with a request for the connection itself. A soft check like the
// stock phrases: sent once, so the discussion is never lost to it. One still there after the last try is left out in
// code with a note; it cites nothing, so no reference is lost. Short sentences in general are not judged: a paragraph
// may open on "This review also has limitations." A peer-review revision that adds an empty connection is refused. The
// checks are public for unit tests.
public static partial class ReviewWriter
{
    private const int EmptyConnectionWords = 8;

    private static readonly Regex EmptyConnectionPattern = new(
        @"^\W*(?:together,\s+)?(?:this|that|it|they|these|those|both|each|(?:the|these|all)\s+(?:(?:" + NumberWordPattern + @"|\d+)\s+)?(?:themes?|findings?|results?|studies|sources))\b" +
        @".*\b(?:complement(?:s|ed|ing)?|complementary|interrelated|(?:are|is)\s+(?:closely\s+)?(?:related|linked|connected)|(?:measure|measured|measures|address|addressed|addresses|cover|covered|covers|examine|examined|examines|capture|captures|captured)\s+different\s+(?:outcomes|things|aspects|dimensions|measures|questions|facets))\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, System.TimeSpan.FromSeconds(1));

    private static bool Uncited(string sentence) => ThematicSynthesis.CitedIn(sentence).Count == 0;

    public static bool EmptyConnection(string sentence)
    {
        string s = (sentence ?? "").Trim();
        return s.Length > 0 && Uncited(s) && PlainEnglish.Words(s) <= EmptyConnectionWords && EmptyConnectionPattern.IsMatch(s);
    }

    public static string? EmptyReadingProblem(string? text, string part) =>
        CitationSupportChecker.SplitSentences(text ?? "").Select(s => s.Trim()).FirstOrDefault(EmptyConnection) is { } sentence
            ? $"{part}: \"{sentence}\" names a connection between the results without saying what it is. Say how they bear on each other (what one explains, limits or adds to another), in a full sentence, or leave the sentence out."
            : null;

    public static string DropEmptyConnections(string? text, string part, List<string> notes) =>
        WithoutSentences(text, EmptyConnection, s =>
            notes.Add($"In {part}, a sentence that named a connection between the results without saying what it is was left out in code; it carried no citation, so no reference was lost: \"{s.Trim()}\""),
            (_, next) => notes.Add(OrphanNote(part, next)));

    public static string? AddedEmptyConnection(string before, string after) =>
        CitationSupportChecker.SplitSentences(after ?? "").Select(s => s.Trim())
            .FirstOrDefault(s => EmptyConnection(s) && !(before ?? "").Contains(s, System.StringComparison.Ordinal)) is { } added
            ? $"it adds \"{added}\", which names a connection between the results without saying what it is"
            : null;
}
