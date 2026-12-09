using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// The words that open a rapid review's brief (decision 0021, docs/roadmap/rapid-review.md, and the shared report style,
// design/README.md, decision 0028): a five-sentence summary in place of a structured abstract, and the scope paragraph.
// Four of the five sentences are written in code from the ledger: what the overview covers, how it searched and what it
// kept, the themes it found, and the shortcuts it took with the agreement of its audit sample. One sentence is the
// model's, taken from the run's abstract, which the front-matter step has already checked: the first sentence of its
// findings after the counts that code writes there, else the first of its interpretation. With neither, a code sentence
// says that every finding below is cited and checked. The topic and the theme names are the run's data and are quoted;
// the year reason, and who the overview is for (#1460), are the reviewer's words. Zero is written in words, and no sentence opens on a numeral.
public static class RapidSummaryText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public const string NoModelSentence = "Each finding below is cited, and every citation was checked against the study it cites.";

    public static string Summary(ReviewState state, string? abstractText, bool themed) => string.Join(" ", Sentences(state, abstractText, themed));

    public static IReadOnlyList<string> Sentences(ReviewState state, string? abstractText, bool themed)
    {
        var book = themed ? state.ThematicSynthesis : null;
        int included = state.Stats.Included;
        return new[]
        {
            $"This rapid review gives a fast overview of research on “{state.SearchQuery.Trim()}”.",
            $"It searched {Join(Databases(state))} for records in {RapidProfile.Language}{Years(state)}, screened {Count(state.Stats.Screened, "record")} and included {Count(included, "study", "studies")}.",
            Themes(book, included),
            ModelSentence(state, abstractText, book) ?? NoModelSentence,
            $"To be fast it cut breadth, not checks: it searched fewer sources, kept {RapidProfile.Language} records only and did no citation chaining; {Screening(state.TargetedScreening)}; and every citation was still checked against its source.",
        };
    }

    public static string Scope(ReviewState state)
    {
        var sentences = new List<string> { $"This brief is a fast starting point on “{state.SearchQuery.Trim()}”, not a full systematic review." };
        if (state.ReviewObjective.Trim().TrimEnd('.') is { Length: > 0 } aim) sentences.Add($"The reviewer's aim: “{aim}”.");
        var questions = state.ResearchQuestions.Where(q => !string.IsNullOrWhiteSpace(q)).Select(q => q.Trim()).ToList();
        for (int i = 0; i < questions.Count; i++)
            sentences.Add($"RQ{i + 1}: {questions[i]}{(questions[i][^1] is '.' or '?' or '!' ? "" : ".")}");
        if (state.YearFrom > 0 && state.YearTo > 0)
            sentences.Add($"It covers studies in {RapidProfile.Language} published from {state.YearFrom} to {state.YearTo}" +
                (string.IsNullOrWhiteSpace(state.YearReason) ? "." : $", because “{state.YearReason.Trim().TrimEnd('.')}”."));
        if (!string.IsNullOrWhiteSpace(state.Audience))
            sentences.Add($"The reviewer made it for “{state.Audience.Trim().TrimEnd('.')}”.");
        sentences.Add("The box below lists every shortcut it took and the bias each may bring, and the full method is in the appendix.");
        return string.Join(" ", sentences);
    }

    private static string Themes(ThematicCodebook? book, int included)
    {
        if (included == 0) return "No study met the criteria, so this overview has no findings.";
        if (book is not { Themes.Count: > 0 }) return "The included studies could not be grouped into themes.";
        var names = book.Themes.Select(t => $"“{t.Name.Trim()}”").ToList();
        return names.Count == 1 ? $"The studies form one theme, {names[0]}." : $"The studies form {Word(names.Count)} themes: {Join(names)}.";
    }

    private static string? ModelSentence(ReviewState state, string? abstractText, ThematicCodebook? book)
    {
        var parts = AbstractParts.Split(abstractText);
        string counts = AbstractFrame.CountsText(state.Stats, book?.Themes.Count ?? 0, book?.Uncoded.Count ?? 0);
        string? results = parts.FirstOrDefault(p => p.Heading == "Results")?.Text;
        string findings = results != null && counts.Length > 0 && results.StartsWith(counts, System.StringComparison.Ordinal) ? results[counts.Length..].Trim() : "";
        string interpretation = parts.FirstOrDefault(p => p.Heading == "Interpretation")?.Text ?? "";
        return new[] { findings, interpretation }.Select(t => CitationSupportChecker.SplitSentences(t).FirstOrDefault()).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
    }

    private static string Screening(TargetedScreeningRecord? t)
    {
        if (t == null) return "each record was screened as the protocol set out";
        string kappa = t.AuditKappa is double k ? k.ToString("0.00", Inv) : "";
        if (t.EveryRecordTwice && kappa.Length > 0)
            return $"every record was screened twice, because the audit sample's agreement (kappa {kappa}) was below {RapidProfile.KappaForSingleScreening.ToString("0.0", Inv)}";
        if (t.Screened > 0 && t.ScreenedTwice >= t.Screened) return "every record was screened twice";
        string twice = $"{t.ScreenedTwice.ToString(Inv)} of {Count(t.Screened, "record")} were screened twice";
        return kappa.Length == 0 ? twice : $"{twice}, and the audit sample's agreement (kappa {kappa}) let the rest be screened once";
    }

    private static List<string> Databases(ReviewState state) =>
        state.SelectedSources.Except(state.UnavailableSources).Select(SourceCatalog.DisplayNameFor).ToList();

    private static string Years(ReviewState state) => state.YearFrom > 0 && state.YearTo > 0 ? $" published from {state.YearFrom} to {state.YearTo}" : "";

    private static string Count(int n, string one, string? many = null) => $"{(n == 0 ? "no" : n.ToString(Inv))} {(n == 1 ? one : many ?? one + "s")}";

    private static string Word(int n) => n switch { 2 => "two", 3 => "three", _ => n.ToString(Inv) };

    private static string Join(IReadOnlyList<string> parts) => parts.Count switch
    {
        0 => "no database",
        1 => parts[0],
        _ => string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1],
    };
}
