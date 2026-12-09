using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The parts of a systematic review's abstract that are written in code (issue #1030), so the abstract follows the
// PRISMA 2020 for Abstracts checklist (Page et al., 2021, BMJ 372:n71, Box 2) and rule 2 of AGENTS.md: the method and
// the counts are never the model's. Code writes the objectives (the protocol's objective and questions, quoted as
// data), the methods (sources and the day of the search, the eligibility criteria, the appraisal tool and the synthesis
// method), the opening of the results (records identified, every removal before screening, screened, included, and
// the studies placed in no theme, as the flow diagram counts them), funding and registration. The model writes the
// background, the findings that follow the counts, the limitations of the evidence and the interpretation.
//
// The parts carry the headings AbstractParts recognises, in PRISMA order, one paragraph each. A criterion longer than
// MaxCriterionWords, or two longer than MaxCriteriaWords together, are pointed to in the methods instead of quoted
// (#1496: the Razaq run 3d91b732 quoted 45 words of criteria, left the model its minimum of words, and its sentences
// lost their nouns and verbs), and so are questions longer than
// MaxQuestionWords together, so the whole abstract stays near WordLimit words. A search day that was not recorded is
// said to be missing, never guessed. Zero is written in words, and no sentence opens on a numeral.
//
// The model's findings follow the counts and must not give them again (issue #1115): in benchmark runs 90122856 and
// 663ec7b9 the findings opened by restating the records identified, removed and screened, so the reader met the same
// sentence twice. RepeatedCountsProblem names findings that speak of records and give the number identified or screened
// (Identified, Screened); the front-matter call sends them back once. A frame without these numbers checks nothing.
// The same holds for the studies included and the themes (Included, Themes): in the Razaq rerun b8722494 "The review
// included 34 studies, grouped into 6 themes." was followed by "The 34 studies formed six themes." A findings sentence
// that says the included count was included, or gives the included count and the number of themes together, counts as a
// repeat; one that only uses the included count as a denominator ("12 of the 34 studies") does not.
// The records the peer-reviewed-only filter removed are a removal before screening, not part of the screened count (#1145).
public sealed record AbstractFrame(string Objectives, string Methods, string Counts, string Funding, string Registration,
    int Identified = 0, int Screened = 0, int Included = 0, int Themes = 0)
{
    public const int WordLimit = 300;
    public const int MinModelWords = 100;
    public const int MaxCriterionWords = 30;
    public const int MaxCriteriaWords = 40;
    public const int MaxQuestionWords = 45;

    public static readonly IReadOnlyList<string> ModelHeadings = new[] { "Background", "Results", "Limitations", "Interpretation" };
    public static readonly IReadOnlyList<string> CodeHeadings = new[] { "Objectives", "Methods", "Funding", "Registration" };

    public int Words => new[] { Objectives, Methods, Counts, Funding, Registration }.Sum(WordCount);

    public int ModelWordBudget => Math.Max(MinModelWords, WordLimit - Words);

    public string CodeText => $"[Objectives: {Objectives}] [Methods: {Methods}] [Results (opening): {Counts}] [Funding: {Funding}] [Registration: {Registration}]";

    private static readonly Regex RecordWords = new(@"\b(?:records?|identified|screened|duplicates?)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex IncludedWord = new(@"\binclu(?:ded|sion)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ThemeWords = new(@"\bthemes?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public string? RepeatedCountsProblem(string? findings)
    {
        if (string.IsNullOrWhiteSpace(findings)) return null;
        var repeated = new List<string>();
        if (RecordWords.IsMatch(findings))
        {
            var numbers = ReviewWriter.NumbersIn(findings);
            repeated.AddRange(new[] { (Count: Identified, What: "records identified"), (Count: Screened, What: "records screened") }
                .Where(c => c.Count > 0 && numbers.Contains(c.Count.ToString())).Select(c => $"the {c.Count} {c.What}"));
        }
        if (Included > 0 && Regex.Split(findings, @"(?<=[.!?])\s+").Any(RestatesIncluded))
            repeated.Add(Themes > 0 ? $"the {Included} {(Included == 1 ? "study" : "studies")} included and the {Themes} themes" : $"the {Included} {(Included == 1 ? "study" : "studies")} included");
        return repeated.Count == 0 ? null
            : $"the findings give {string.Join(" and ", repeated)} again, but the counts written in code just before them already give them; " +
              "leave the counts out of the findings and start with what the studies found.";
    }

    private bool RestatesIncluded(string sentence)
    {
        var counts = ReviewWriter.CountsIn(sentence);
        if (!counts.Contains(Included.ToString())) return false;
        return IncludedWord.IsMatch(sentence) || (Themes > 0 && counts.Contains(Themes.ToString()) && ThemeWords.IsMatch(sentence));
    }

    public static int WordCount(string? text) => (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    public static string ModelText(string? background, string? results, string? limitations, string? interpretation) =>
        string.Join("\n\n", new[] { ("Background", background), ("Results", results), ("Limitations", limitations), ("Interpretation", interpretation) }
            .Where(p => !string.IsNullOrWhiteSpace(p.Item2)).Select(p => $"{p.Item1}: {p.Item2!.Trim()}"));

    public string Assemble(string? modelText)
    {
        var model = AbstractParts.Split(modelText).Where(p => p.Heading != null).GroupBy(p => p.Heading!)
            .ToDictionary(g => g.Key, g => string.Join(" ", g.Select(p => p.Text)));
        string? Part(string heading) => model.TryGetValue(heading, out var text) ? text : null;
        var parts = new List<(string Heading, string? Text)>
        {
            ("Background", Part("Background")),
            ("Objectives", Objectives),
            ("Methods", Methods),
            ("Results", string.Join(" ", new[] { Counts, Part("Results") }.Where(t => !string.IsNullOrWhiteSpace(t)))),
            ("Limitations", Part("Limitations")),
            ("Interpretation", Part("Interpretation")),
            ("Funding", Funding),
            ("Registration", Registration),
        };
        return string.Join("\n\n", parts.Where(p => !string.IsNullOrWhiteSpace(p.Text)).Select(p => $"{p.Heading}: {p.Text!.Trim()}"));
    }

    public static (string Model, string Code) Written(string? abstractText, string? counts)
    {
        var parts = AbstractParts.Split(abstractText);
        if (!parts.Any(p => p.Heading == "Methods")) return (abstractText ?? "", "");
        var model = new List<string>();
        var code = new List<string>();
        foreach (var part in parts)
        {
            if (CodeHeadings.Contains(part.Heading)) code.Add(part.Text);
            else if (part.Heading == "Results" && !string.IsNullOrWhiteSpace(counts) && part.Text.StartsWith(counts, StringComparison.Ordinal))
            {
                code.Add(counts);
                if (part.Text[counts.Length..].Trim() is { Length: > 0 } rest) model.Add(rest);
            }
            else model.Add(part.Text);
        }
        return (string.Join("\n\n", model), string.Join("\n\n", code));
    }

    public static AbstractFrame For(ReviewState state, string topic, string objective, string inclusion, string exclusion,
        IReadOnlyList<string> sourceNames, bool thematic, int unplaced, string funding)
    {
        var extractions = state.Extractions ?? new List<StudyExtraction>();
        bool appraised = extractions.Any(e => e.Error == null && e.Appraisal.Count > 0);
        DateTime? searched = state.SearchLogs.Count > 0 && state.Timestamp != default ? state.Timestamp : null;
        return new AbstractFrame(
            ObjectivesText(objective, state.ResearchQuestions, topic),
            MethodsText(sourceNames, searched, state.CitationChainingRequested, inclusion, exclusion, state.YearFrom, state.YearTo,
                state.PeerReviewOnlyToggle, state.Stats.Included, appraised, thematic),
            CountsText(state.Stats, thematic ? state.ThematicSynthesis?.Themes.Count ?? 0 : 0, unplaced),
            FundingText(funding),
            RegistrationText(!string.IsNullOrWhiteSpace(state.ProtocolSha256)),
            state.Stats.TotalIdentified, PrismaFlowCounts.ScreenedByModel(state.Stats), state.Stats.Included,
            thematic ? state.ThematicSynthesis?.Themes.Count ?? 0 : 0);
    }

    public static string ObjectivesText(string? objective, IReadOnlyList<string>? questions, string topic)
    {
        string goal = Unquoted(objective);
        var asked = (questions ?? Array.Empty<string>()).Where(q => !string.IsNullOrWhiteSpace(q)).Select(q => q.Trim()).ToList();
        string aim = goal.Length > 0 ? $"The objective set in the protocol was “{goal}”." : $"The review set out to map the literature on “{Unquoted(topic)}”.";
        if (asked.Count == 0) return aim;
        string count = Number(asked.Count, "research question", "research questions");
        if (asked.Sum(WordCount) > MaxQuestionWords) return $"{aim} It asked {count}, listed in the methods.";
        string list = string.Join("; ", asked.Select((q, i) => $"({ReviewWriter.QuestionId(i)}) {q.TrimEnd('.', ' ')}"));
        return $"{aim} It asked {count}: {list}{(list.EndsWith('?') ? "" : ".")}";
    }

    public static string MethodsText(IReadOnlyList<string> sourceNames, DateTime? searched, bool chaining, string inclusion, string exclusion,
        int yearFrom, int yearTo, bool peerReviewOnly, int included, bool appraised, bool thematic)
    {
        var sentences = new List<string>();
        if (sourceNames.Count == 0) sentences.Add("No database was searched.");
        else
        {
            string when = searched is { } day ? $" on {day:yyyy-MM-dd} (UTC)" : "; the day of the search was not recorded";
            sentences.Add($"The search covered {Join(sourceNames)}{when}.");
            if (chaining) sentences.Add("The citations of the included studies were followed once through OpenAlex.");
        }
        string inc = Unquoted(inclusion), exc = Unquoted(exclusion);
        var limits = new List<string>();
        if (yearFrom > 0 && yearTo > 0) limits.Add($"published from {yearFrom} to {yearTo}");
        if (peerReviewOnly) limits.Add("peer reviewed");
        string limitText = limits.Count == 0 ? "" : $" Eligible records were {string.Join(" and ", limits)}.";
        if (inc.Length == 0 && exc.Length == 0) sentences.Add("Records were screened against the eligibility criteria set out in the methods." + limitText);
        else if (WordCount(inc) > MaxCriterionWords || WordCount(exc) > MaxCriterionWords || WordCount(inc) + WordCount(exc) > MaxCriteriaWords)
            sentences.Add("Records were screened against the inclusion and exclusion criteria set out in the methods." + limitText);
        else
        {
            string rule = inc.Length > 0 && exc.Length > 0 ? $"if they met the inclusion criterion “{inc}” and not the exclusion criterion “{exc}”"
                : inc.Length > 0 ? $"if they met the inclusion criterion “{inc}”" : $"unless they met the exclusion criterion “{exc}”";
            sentences.Add($"Records were eligible {rule}.{limitText}");
        }
        if (included == 0) sentences.Add("No study was included, so none was appraised or synthesised.");
        else
        {
            sentences.Add(appraised ? "Study quality was appraised with the Mixed Methods Appraisal Tool (MMAT, 2018)."
                : "No included study could be appraised for quality.");
            sentences.Add(thematic ? "The findings were synthesised thematically, in words, without a meta-analysis."
                : "The findings were synthesised narratively, in words, without a meta-analysis.");
        }
        return string.Join(" ", sentences.Select(s => s.Trim()));
    }

    public static string CountsText(ReviewStats s, int themes, int unplaced)
    {
        var removals = new List<string>();
        if (s.DuplicatesRemoved > 0) removals.Add(Number(s.DuplicatesRemoved, "duplicate", "duplicates"));
        if (s.OutsideDateRange > 0) removals.Add($"{Number(s.OutsideDateRange, "record", "records")} outside the year range");
        if (s.OtherLanguage > 0) removals.Add($"{Number(s.OtherLanguage, "record", "records")} not in English");
        if (s.CappedBeyondMaxResults > 0) removals.Add($"{Number(s.CappedBeyondMaxResults, "record", "records")} over the per-source cap");
        if (s.FailedPeerReviewCheck > 0) removals.Add($"{Number(s.FailedPeerReviewCheck, "record", "records")} not peer reviewed");
        if (s.ScreeningErrors > 0) removals.Add($"{Number(s.ScreeningErrors, "record", "records")} that could not be screened");
        int removed = s.DuplicatesRemoved + s.OutsideDateRange + s.OtherLanguage + s.CappedBeyondMaxResults + s.FailedPeerReviewCheck + s.ScreeningErrors;
        string identified = Number(s.TotalIdentified, "record", "records");
        int screened = PrismaFlowCounts.ScreenedByModel(s);
        string screening = removals.Count == 0
            ? $"Of {identified} identified, {(s.DuplicatesRemoved == 0 ? "no duplicates were found and " : "")}{screened} {(screened == 1 ? "was" : "were")} screened."
            : $"Of {identified} identified, {Join(removals)} {(removed == 1 ? "was" : "were")} removed, and {screened} {(screened == 1 ? "was" : "were")} screened.";
        if (s.TotalIdentified == 0) screening = "The search identified no records.";
        if (s.Included == 0) return $"{screening} The review included no study.";
        string included = $"The review included {Number(s.Included, "study", "studies")}";
        if (themes > 0) included += $", grouped into {Number(themes, "theme", "themes")}";
        if (unplaced > 0) included += $"; {Number(unplaced, "study was", "studies were")} placed in no theme";
        return $"{screening} {included}.";
    }

    public static string FundingText(string? funding) =>
        string.IsNullOrWhiteSpace(funding) ? PaperDeclarations.ToComplete : funding.Trim();

    public static string RegistrationText(bool protocol) => protocol
        ? "The review was not registered. Its protocol was fingerprinted before the search and is in the run archive."
        : "The review was not registered, and no protocol was recorded.";

    private static string Number(int n, string one, string many) => n == 0 ? $"no {many}" : $"{n} {(n == 1 ? one : many)}";

    private static string Unquoted(string? text) =>
        (text ?? "").Replace('“', '"').Replace('”', '"').Trim().Trim('"', ' ').TrimEnd('.', ' ');

    private static string Join(IReadOnlyList<string> items) => items.Count switch
    {
        0 => "",
        1 => items[0],
        2 => $"{items[0]} and {items[1]}",
        _ => $"{string.Join(", ", items.Take(items.Count - 1))} and {items[^1]}",
    };
}
