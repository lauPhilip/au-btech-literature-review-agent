using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Screening against each part of the inclusion criterion (issue #564). In run 289a0d3e the criterion asked for "some
// form of evaluation", and two records were let in on a proposal and on an abstract that "suggests" an evaluation. The
// screener now names each part of the criterion, copied word for word, and says yes, no or unclear; a yes needs words
// copied from the title or abstract. Code keeps a record only when every requirement is shown with a quote found there;
// a yes without one becomes unclear, and every change is written into the part's note and the reasoning. The parts are
// optional, so an older answer stays valid. Parts that are alternatives of one requirement ("an agent framework or
// orchestration loop") need only one of them shown (#670). The rule is kept simple on purpose, with no Boolean parsing: a
// part that starts with "or" or "and/or" is an alternative to the one before, two parts that are the two sides of one
// "X or Y" (or "X and/or Y") phrase of the criterion are alternatives, and "and" never makes an alternative.
// A part about the record's form rather than its content, such as "are full papers in English", can never be shown
// by a title or abstract, so in benchmark run 90122856 it excluded 34 records the screener had included (#1111). The
// screener may mark such a part "form"; code accepts that only for a short part that names a form property (FormWords)
// and notes it on the part, and a content part marked "form" becomes unclear and still needs its quote.
// A part counts as copied from the criterion when its words appear there in order, within a short stretch, with at
// most one word changed or left out (IsCopiedFrom). In benchmark run 663ec7b9 the screener wrote "measure or evaluate
// their outcome" for "the outcome", and every such answer failed until 89 records went unscreened (#1113).
// A record with no abstract has nothing to quote, so in benchmark runs 28a57554 and 26fb8662 on-topic studies were
// excluded as "too little information" (#1157). Such a record stays Included when its parts are only unclear; a part the
// record shows it does not meet still excludes it, and the subject check still rejects an off-topic title.
public sealed class CriterionCheck
{
    public string Part { get; set; } = "";
    public string Met { get; set; } = "";
    public string? Quote { get; set; }
    public string? Note { get; set; }
}

public static partial class CriterionParts
{
    public const string Yes = "yes", No = "no", Unclear = "unclear", Form = "form";

    public const int MaxFormPartWords = 8;

    public const string Procedure = """
        CRITERION PARTS:
        Split the inclusion thresholds into their separate requirements, for example "describe or evaluate an agent framework" and "with some form of evaluation". Copy each part word for word from the inclusion thresholds. For each part, say whether this record shows it:
        - "yes" only with a quote, copied word for word from the title or abstract, that shows the part;
        - "no" when the record shows that it does not meet the part;
        - "unclear" when the record does not say;
        - "form" only for a part about the record's form, not its content: its language, whether it is a full paper, its publication type or peer review. A title and abstract cannot show these, so no quote is needed.
        A proposal, a design or a plan is not an evaluation, and a record that only "suggests" a part does not show it. Decide Included only when every part is "yes".
        """;

    public const string AlternativesRule = """
        Alternatives joined by "or" are one requirement, for example "an agent framework or orchestration loop": either alternative is enough. Keep them in one part, or give each alternative as its own part right after the other. An alternative may be "no" or "unclear" when another alternative of the same requirement is "yes"; that requirement is then shown.
        """;

    public const string AnswerField = """
        Add to that JSON object the field "criteriaParts": [{"part":"words copied from the inclusion thresholds","met":"yes, no, unclear or form","quote":"words copied from the title or abstract, only when yes"}].
        """;

    public static string? Problem(ScreeningAnswer answer, string inclusionCriteria)
    {
        if (answer.CriteriaParts is not { Count: > 0 } parts) return null;
        string criterion = Canonical(inclusionCriteria);
        foreach (var part in parts)
        {
            if (string.IsNullOrWhiteSpace(part.Part)) return "every entry of criteriaParts needs a part.";
            if (!LlmJson.OneOf(part.Met, Yes, No, Unclear, Form)) return "met must be \"yes\", \"no\", \"unclear\" or \"form\".";
            if (criterion.Length > 0 && !IsCopiedFrom(part.Part, inclusionCriteria))
                return $"The part \"{part.Part.Trim()}\" is not in the inclusion thresholds. Copy each part word for word from them.";
        }
        if (answer.IsIncluded && Requirements(parts, inclusionCriteria).Any(g =>
                g.Any(p => LlmJson.OneOf(p.Met?.Trim(), No)) && !g.Any(p => LlmJson.OneOf(p.Met?.Trim(), Yes, Form))))
            return "A record that does not meet a part of the inclusion thresholds cannot be Included.";
        return null;
    }

    public static ScreeningAnswer Apply(ScreeningAnswer answer, AcademicPaper paper, string inclusionCriteria = "")
    {
        if (answer.CriteriaParts is not { Count: > 0 } parts) return answer;
        string record = $"{paper.Title}\n{paper.Abstract}";
        foreach (var part in parts)
        {
            part.Part = part.Part.Trim();
            part.Met = part.Met.Trim().ToLowerInvariant();
            part.Quote = string.IsNullOrWhiteSpace(part.Quote) ? null : part.Quote.Trim();
            if (part.Met == Yes && !CitationSupportChecker.QuoteOccursIn(part.Quote, record))
            {
                part.Met = Unclear;
                part.Note = part.Quote == null
                    ? "Marked unclear in code: no quote from the record was given."
                    : "Marked unclear in code: the quote was not found in the title or abstract.";
            }
            else if (part.Met == Form)
            {
                bool accepted = IsFormPart(part.Part);
                if (!accepted) part.Met = Unclear;
                part.Quote = null;
                part.Note = accepted
                    ? "Accepted in code as a part about the record's form, which a title and abstract cannot show; it was not checked."
                    : "Marked unclear in code: this part is about the record's content, not its form, so it needs a quote.";
            }
        }
        var groups = Requirements(parts, inclusionCriteria);
        foreach (var group in groups.Where(g => g.Count > 1))
            foreach (var part in group)
            {
                string others = string.Join(" or ", group.Where(p => p != part).Select(p => $"\"{p.Part}\""));
                string note = $"Checked as an alternative to {others}; one alternative is enough.";
                part.Note = part.Note == null ? note : $"{part.Note} {note}";
            }
        var unmet = groups.Where(g => !g.Any(p => p.Met is Yes or Form)).ToList();
        if (!answer.IsIncluded || unmet.Count == 0) return answer;
        if (string.IsNullOrWhiteSpace(PlaceholderAbstract.Clean(paper.Abstract)) && !unmet.Any(g => g.All(p => p.Met == No)))
            return KeepWithoutAbstract(answer, unmet);

        bool notMet = unmet.Any(g => g.All(p => p.Met == No));
        string names = string.Join("; ", unmet.Select(g => string.Join(" or ", g.Select(p => $"\"{p.Part}\""))));
        answer.Decision = "Excluded";
        answer.ExclusionReason = notMet ? ExclusionReasons.InclusionNotMet : ExclusionReasons.TooLittleInformation;
        answer.Reasoning = $"(Excluded in code: the record does not show this part of the inclusion criterion with a quote from its title or abstract: {names}. The screener had decided Included.) {answer.Reasoning}";
        return answer;
    }

    private static ScreeningAnswer KeepWithoutAbstract(ScreeningAnswer answer, List<List<CriterionCheck>> unmet)
    {
        foreach (var part in unmet.SelectMany(g => g))
            part.Note = $"{part.Note} Not held against the record in code: it has no abstract, so a quote could not be found.".Trim();
        string names = string.Join("; ", unmet.Select(g => string.Join(" or ", g.Select(p => $"\"{p.Part}\""))));
        answer.Reasoning = $"(Kept in code: the record has no abstract, so these parts could not be shown with a quote and are left to the full text: {names}.) {answer.Reasoning}";
        return answer;
    }

    public static bool IsCopiedFrom(string? part, string? criterion)
    {
        string[] words = Canonical(part).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string[] source = Canonical(criterion).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return false;
        int allowedMisses = words.Length >= 3 ? 1 : 0, window = words.Length + 3;
        for (int start = 0; start < source.Length; start++)
            if (CommonInOrder(words, source.AsSpan(start, Math.Min(window, source.Length - start))) >= words.Length - allowedMisses) return true;
        return false;
    }

    private static int CommonInOrder(string[] a, ReadOnlySpan<string> b)
    {
        var row = new int[b.Length + 1];
        foreach (string word in a)
        {
            int diagonal = 0;
            for (int j = 1; j <= b.Length; j++)
            {
                int above = row[j];
                row[j] = word == b[j - 1] ? diagonal + 1 : Math.Max(row[j], row[j - 1]);
                diagonal = above;
            }
        }
        return row[b.Length];
    }

    public static bool IsFormPart(string? part)
    {
        string text = $" {Canonical(part)} ";
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= MaxFormPartWords && FormWords().IsMatch(text);
    }

    public static List<List<CriterionCheck>> Requirements(IReadOnlyList<CriterionCheck> parts, string? inclusionCriteria)
    {
        string criterion = $" {Canonical(inclusionCriteria)} ";
        var groups = new List<List<CriterionCheck>>();
        var groupOf = new Dictionary<CriterionCheck, List<CriterionCheck>>();
        foreach (var part in parts)
        {
            string text = Canonical(part.Part);
            List<CriterionCheck>? joins = null;
            if (groups.Count > 0 && LeadingOr().IsMatch(part.Part ?? "")) joins = groups[^1];
            else if (text.Length > 0)
                joins = groupOf.Where(e => Sides(Canonical(e.Key.Part), text, criterion)).Select(e => e.Value).FirstOrDefault();
            if (joins == null) groups.Add(joins = new List<CriterionCheck>());
            joins.Add(part);
            groupOf[part] = joins;
        }
        return groups;
    }

    private static bool Sides(string a, string b, string criterion) =>
        a.Length > 0 && a != b && new[] { " or ", " and or " }.Any(joint =>
            criterion.Contains($" {a}{joint}{b} ", StringComparison.Ordinal) || criterion.Contains($" {b}{joint}{a} ", StringComparison.Ordinal));

    [GeneratedRegex(@" (english|language|languages|full papers?|full texts?|full length|peer reviewed|peer review|journals?|conferences?|proceedings|publication types?|preprints?|book chapters?|written in) ")]
    private static partial Regex FormWords();

    [GeneratedRegex(@"^\s*(and\s*/\s*or|or)\b", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingOr();

    private static string Canonical(string? text) =>
        Regex.Replace((text ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();
}
