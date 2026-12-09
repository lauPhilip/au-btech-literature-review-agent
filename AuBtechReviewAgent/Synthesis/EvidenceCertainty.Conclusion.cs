using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The certainty of the answers as its own sentence after the conclusion, written in code from certainty.json (issue
// #987). Run 63e454a5's conclusion ended "...; on a small evidence base rated low certainty, these mechanisms are
// suggested.": the model had joined the certainty onto its answer and left a clause that says nothing. Answers that share
// their level share one sentence, in the order of their first answer; when their reasons differ, a short sentence per
// answer follows it, and a reason names the study total once, in its first part that counts studies (issue #1439: run
// 8ae1e09d printed "is of high certainty" three times in a row). One
// answer reads: "The evidence for this answer is of low certainty, because it rests on a single study, which was read from the abstract only." It says
// "each answer", not "both answers", since the reasons that follow say "its studies", which needs one answer to refer
// to. The reasons are what kept the rating below high; for one study everything is said of that study, and concerns
// about the same studies share their subject ("both of its studies were read from the abstract only and have no code on
// the question"). The text is empty when no answer is rated. How many studies are not empirical is counted from the
// assessment's NotEmpirical list (issue #1336: run eba2ba51 wrote "some of its four studies are not empirical" for one),
// and a study whose design could not be read is not called non-empirical; a certainty.json written before the list
// existed keeps the older "some" and "most".
public static partial class EvidenceCertainty
{
    private static readonly string[] Ordinals = { "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth" };

    public static string ConclusionSentence(IReadOnlyList<CertaintyAssessment> answers, CertaintyWords? words = null)
    {
        words ??= CertaintyWords.Systematic;
        var rated = answers.Where(a => a.Overall != null).ToList();
        if (rated.Count == 0) return "";
        if (answers.Count == 1) return $"The evidence for this answer is of {rated[0].Overall} certainty{Because(rated[0], "it", words)}.";
        var sentences = new List<string>();
        foreach (var level in rated.GroupBy(a => a.Overall!))
        {
            var group = level.ToList();
            if (group.Count == 1)
            {
                sentences.Add($"The evidence for the answer to {QuestionName(group[0].Number)} is of {level.Key} certainty{Because(group[0], "it", words)}.");
                continue;
            }
            var why = group.Select(a => Because(a, "each", words)).Distinct().ToList();
            if (why.Count == 1)
            {
                string who = group.Count == answers.Count ? "each answer" : $"{(group.Count == rated.Count && rated.Count < answers.Count ? "each of the answers" : "the answers")} to {QuestionsName(group)}";
                sentences.Add($"The evidence for {who} is of {level.Key} certainty{why[0]}.");
                continue;
            }
            var reasons = group.Select(a => Reasons(a, "it", words)).ToList();
            if (reasons.Any(r => r.Length == 0))
            {
                sentences.AddRange(group.Select(a => $"The evidence for the answer to {QuestionName(a.Number)} is of {level.Key} certainty{Because(a, "it", words)}."));
                continue;
            }
            string all = group.Count == answers.Count ? (group.Count == 2 ? "both answers" : $"all {Number(group.Count)} answers") : $"the answers to {QuestionsName(group)}";
            sentences.Add($"The evidence for {all} is of {level.Key} certainty.");
            sentences.AddRange(group.Select((a, i) => $"For {ShortName(a.Number)}, {reasons[i]}."));
        }
        return string.Join(" ", sentences);
    }

    public static string AfterConclusion(string conclusion, CertaintyFile? certainty) =>
        certainty != null && ConclusionSentence(certainty.Answers) is { Length: > 0 } sentence ? conclusion.TrimEnd() + " " + sentence : conclusion;

    private static string QuestionName(int number) => number >= 1 && number <= Ordinals.Length ? $"the {Ordinals[number - 1]} question" : $"question {number}";

    private static string ShortName(int number) => number >= 1 && number <= Ordinals.Length ? $"the {Ordinals[number - 1]}" : $"question {number}";

    private static string QuestionsName(IReadOnlyList<CertaintyAssessment> group) =>
        group.All(a => a.Number >= 1 && a.Number <= Ordinals.Length)
            ? $"the {Join(group.Select(a => Ordinals[a.Number - 1]).ToList())} questions"
            : $"questions {Join(group.Select(a => a.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList())}";

    private static string Because(CertaintyAssessment a, string subject, CertaintyWords words) =>
        Reasons(a, subject, words) is { Length: > 0 } reasons ? ", because " + reasons : "";

    private static string Reasons(CertaintyAssessment a, string subject, CertaintyWords words)
    {
        int n = a.Sources.Count;
        var serious = a.Domains.Where(d => d.Concern == Serious).ToList();
        bool notEmpirical = a.Start is "low" or "moderate";
        if (!notEmpirical && serious.Count == 0) return "";
        string Of(string domain) => domain switch
        {
            Limitations => "fail{s} more than half of {their} " + words.Appraisal + " criteria",
            AbstractOnly => "{was} read from the abstract only",
            Coherence => "{was} placed in a theme by only one of two independent codings",
            Relevance => "{has} no code on the question",
            _ => "",
        };
        var concerns = serious.Where(d => Of(d.Domain).Length > 0).ToList();
        if (n <= 1)
        {
            var said = new List<string>();
            if (a.Start == "low") said.Add(a.NotEmpirical is { Count: 0 } ? "had no text its design could be read from" : "is not empirical");
            said.AddRange(concerns.Select(d => Singular(Of(d.Domain))));
            string rests = n == 0 ? $"{subject} rests on no {words.Source}" : $"{subject} rests on a single {words.Source}";
            return $"{rests}{(said.Count == 0 || n == 0 ? "" : ", which " + Join(said))}";
        }
        var parts = new List<string>();
        if (serious.Any(d => d.Domain == Adequacy)) parts.Add($"{subject} rests on only {Count(n, words)}");
        string? design = Design(a, n, words);
        bool named = design != null;
        if (design != null) parts.Add(design);
        foreach (var group in concerns.GroupBy(d => string.Join(",", d.Sources.OrderBy(r => r))))
        {
            int k = group.First().Sources.Count;
            string who = named
                ? k >= n ? (n == 2 ? "both" : $"all {Number(n)}") : Number(k)
                : k >= n ? (n == 2 ? $"both of its {words.Sources}" : $"all of its {Count(n, words)}") : $"{Number(k)} of its {Count(n, words)}";
            named = true;
            parts.Add($"{who} {Join(group.Select(d => k == 1 ? Singular(Of(d.Domain)) : Plural(Of(d.Domain))).ToList())}");
        }
        return Join(parts);
    }

    private static string? Design(CertaintyAssessment a, int n, CertaintyWords words)
    {
        if (a.Start is not ("low" or "moderate")) return null;
        if (a.NotEmpirical is not { } notEmpirical)
            return a.Start == "low"
                ? n == 2 ? $"neither of its two {words.Sources} is empirical" : $"most of its {Count(n, words)} are not empirical"
                : n == 2 ? $"one of its two {words.Sources} is not empirical" : $"some of its {Count(n, words)} are not empirical";
        int k = notEmpirical.Count;
        if (k == 0) return n == 2 ? $"neither of its two {words.Sources} had a text its design could be read from" : $"none of its {Count(n, words)} had a text its design could be read from";
        if (k >= n) return n == 2 ? $"neither of its two {words.Sources} is empirical" : $"none of its {Count(n, words)} is empirical";
        return $"{Number(k)} of its {Count(n, words)} {(k == 1 ? "is" : "are")} not empirical";
    }

    private static string Singular(string s) => s.Replace("{s}", "s").Replace("{their}", "its").Replace("{was}", "was").Replace("{has}", "has");
    private static string Plural(string s) => s.Replace("{s}", "").Replace("{their}", "their").Replace("{was}", "were").Replace("{has}", "have");
}
