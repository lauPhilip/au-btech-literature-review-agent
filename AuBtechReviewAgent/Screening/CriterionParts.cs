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
// In the Kozak reruns 460d00ba and 6f5b2587 (#1177) 32 to 39 records still failed: the screener wrote the topic where the
// criterion says "them", or began the part with the prompt's label "Inclusion Thresholds:". A pronoun of the criterion
// now stands for up to MaxPronounWords words of the part, as long as half the part's words are copied, and a short leading label
// ending in a colon is left out. Two parts are the sides of one "X or Y" when each is such a near copy of its side and
// meets the "or" with its own end word, read without any words in brackets, so a near-copied alternative is no longer
// a requirement of its own.
// A record with no abstract can show a part only through its title, so a quote is often impossible. In the benchmark
// reruns of 7 December 2026 two of the reviews' own studies were excluded for that alone (#1157). For such a record a
// requirement that is only unclear no longer excludes it: the screener's Included stands, the reasoning says which
// parts the title could not show, and the record goes on, low confidence and flagged, to its full text. A "no" still
// excludes it.
// The screener stretched key terms to fit: any graph became a knowledge graph, any output an algorithm (#1189). The
// procedure now defines those terms and asks for a quote that holds the key term, and a "yes" whose quote holds no word
// of the part (KeyTermCheck) becomes unclear, with a note. A part that asks only for outcomes is shown by a figure or a
// word of evaluation instead, and its note says so (OutcomeEvidenceCheck, #1297). A learned agent, policy or neural
// solver, and the plan or strategy it outputs, is not an algorithm unless the study reads out a procedure that runs
// without the model: Tasarsu run 1161fec5 included treatment plans and trading agents as algorithms (#1359).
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

    public const string KeyTermRule = """
        Hold each part to its key term as the criterion means it, not to something like it: first name what the study itself produces or uses, then check that this is what the key term names. A knowledge graph is a graph of entities and their relations, not any neural network that works on graphs; an algorithm is a procedure, heuristic or program, not a solution, a design or a molecule that one finds. A model trained to do the task itself, such as a reinforcement-learning agent, a learned policy or a neural solver, is not a new algorithm, and neither is the plan, strategy or schedule it outputs; it counts only when the study reads out a procedure, heuristic or program that can be run without the model. A quote for "yes" must contain the key term itself or its usual abbreviation, such as "LLM" for "large language model".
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
            else if (part.Met == Yes && !KeyTermCheck.Names(part.Quote, part.Part))
            {
                part.Met = Unclear;
                part.Note = KeyTermCheck.AsksForOutcomes(part.Part)
                    ? "Marked unclear in code: the quote holds no figure and no word of evaluation, so it does not show the result the part asks for."
                    : "Marked unclear in code: the quote holds no word of the part, so it shows something like the part rather than the part itself.";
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

        bool notMet = unmet.Any(g => g.All(p => p.Met == No));
        string names = string.Join("; ", unmet.Select(g => string.Join(" or ", g.Select(p => $"\"{p.Part}\""))));
        if (!notMet && string.IsNullOrWhiteSpace(paper.Abstract))
        {
            answer.Reasoning = $"(Kept in code: the record has no abstract, so its title alone cannot show this part of the inclusion criterion with a quote: {names}. It goes on to its full text, flagged for a person.) {answer.Reasoning}";
            return answer;
        }
        answer.Decision = "Excluded";
        answer.ExclusionReason = notMet ? ExclusionReasons.InclusionNotMet : ExclusionReasons.TooLittleInformation;
        answer.Reasoning = $"(Excluded in code: the record does not show this part of the inclusion criterion with a quote from its title or abstract: {names}. The screener had decided Included.) {answer.Reasoning}";
        return answer;
    }

    public const int MaxPronounWords = 6;

    public static bool IsCopiedFrom(string? part, string? criterion) => CopiedFrom(PartWords(part), Words(criterion));

    private static bool CopiedFrom(string[] words, string[] source)
    {
        if (words.Length == 0) return false;
        int allowedMisses = words.Length >= 3 ? 1 : 0, window = words.Length + 3;
        for (int start = 0; start < source.Length; start++)
        {
            var (matched, literal) = Align(words, source.AsSpan(start, Math.Min(window, source.Length - start)));
            if (literal * 2 >= words.Length && matched >= words.Length - allowedMisses) return true;
        }
        return false;
    }

    private static (int Matched, int Literal) Align(string[] a, ReadOnlySpan<string> b)
    {
        var best = new (int Matched, int Literal)[a.Length + 1, b.Length + 1];
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
            {
                var cell = Max(best[i - 1, j], best[i, j - 1]);
                if (a[i - 1] == b[j - 1]) cell = Max(cell, (best[i - 1, j - 1].Matched + 1, best[i - 1, j - 1].Literal + 1));
                if (Pronouns.Contains(b[j - 1]))
                    for (int k = 1; k <= Math.Min(MaxPronounWords, i); k++)
                        cell = Max(cell, (best[i - k, j - 1].Matched + k, best[i - k, j - 1].Literal));
                best[i, j] = cell;
            }
        return best[a.Length, b.Length];
    }

    private static (int Matched, int Literal) Max((int Matched, int Literal) x, (int Matched, int Literal) y) =>
        x.Matched != y.Matched ? (x.Matched > y.Matched ? x : y) : (x.Literal >= y.Literal ? x : y);

    private static readonly HashSet<string> Pronouns = new(StringComparer.Ordinal) { "it", "its", "they", "them", "their", "this", "these", "those" };

    public static bool IsFormPart(string? part)
    {
        string text = $" {Canonical(part)} ";
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= MaxFormPartWords && FormWords().IsMatch(text);
    }

    public static List<List<CriterionCheck>> Requirements(IReadOnlyList<CriterionCheck> parts, string? inclusionCriteria)
    {
        string[] criterion = Words(Parenthesis().Replace(inclusionCriteria ?? "", " "));
        var groups = new List<List<CriterionCheck>>();
        var groupOf = new Dictionary<CriterionCheck, List<CriterionCheck>>();
        foreach (var part in parts)
        {
            string[] text = SideWords(part.Part);
            List<CriterionCheck>? joins = null;
            if (groups.Count > 0 && LeadingOr().IsMatch(part.Part ?? "")) joins = groups[^1];
            else if (text.Length > 0)
                joins = groupOf.Where(e => Sides(SideWords(e.Key.Part), text, criterion)).Select(e => e.Value).FirstOrDefault();
            if (joins == null) groups.Add(joins = new List<CriterionCheck>());
            joins.Add(part);
            groupOf[part] = joins;
        }
        return groups;
    }

    private static bool Sides(string[] a, string[] b, string[] criterion) =>
        a.Length > 0 && !a.SequenceEqual(b) && (Joined(a, b, criterion) || Joined(b, a, criterion));

    private static bool Joined(string[] left, string[] right, string[] criterion)
    {
        for (int j = 1; j < criterion.Length - 1; j++)
        {
            if (criterion[j] != "or") continue;
            int end = criterion[j - 1] == "and" && j >= 2 ? j - 1 : j;
            if (left[^1] != criterion[end - 1] || right[0] != criterion[j + 1]) continue;
            int from = Math.Max(0, end - left.Length - 3);
            if (CopiedFrom(left, criterion[from..end]) && CopiedFrom(right, criterion[(j + 1)..Math.Min(criterion.Length, j + 1 + right.Length + 3)])) return true;
        }
        return false;
    }

    [GeneratedRegex(@" (english|language|languages|full papers?|full texts?|full length|peer reviewed|peer review|journals?|conferences?|proceedings|publication types?|preprints?|book chapters?|written in) ")]
    private static partial Regex FormWords();

    [GeneratedRegex(@"^\s*(and\s*/\s*or|or)\b", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingOr();

    [GeneratedRegex(@"^\s*\p{L}+(?:[ \-]\p{L}+){0,2}\s*:\s*(?=\S)")]
    private static partial Regex LeadingLabel();

    [GeneratedRegex(@"\([^()]*\)")]
    private static partial Regex Parenthesis();

    private static string[] SideWords(string? part) => PartWords(Parenthesis().Replace(part ?? "", " "));

    private static string[] PartWords(string? part) => Words(LeadingLabel().Replace(part ?? "", ""));

    private static string[] Words(string? text) => Canonical(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static string Canonical(string? text) =>
        Regex.Replace((text ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();
}
