using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The certainty of the answers as its own sentence after the conclusion, written in code from certainty.json (issue
// #987). Run 63e454a5's conclusion ended "...; on a small evidence base rated low certainty, these mechanisms are
// suggested.": the model had joined the certainty onto its answer and left a clause that says nothing. There is one
// sentence per rated answer, or one for all of them when they share their level and their reasons: "The evidence for
// this answer is of low certainty, because it rests on a single study, which was read from the abstract only." It says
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
        var each = rated.Select(a => (Answer: a, Level: a.Overall!, Why: Because(a, rated.Count > 1 ? "each" : "it", words))).ToList();
        if (rated.Count > 1 && each.Select(x => (x.Level, x.Why)).Distinct().Count() == 1)
        {
            string all = rated.Count == answers.Count ? "each answer" : $"each of the answers to {Join(rated.Select(a => QuestionName(a.Number)).ToList())}";
            return $"The evidence for {all} is of {each[0].Level} certainty{each[0].Why}.";
        }
        if (answers.Count == 1) return $"The evidence for this answer is of {each[0].Level} certainty{Because(rated[0], "it", words)}.";
        return string.Join(" ", rated.Select(a => $"The evidence for the answer to {QuestionName(a.Number)} is of {a.Overall} certainty{Because(a, "it", words)}."));
    }

    public static string AfterConclusion(string conclusion, CertaintyFile? certainty) =>
        certainty != null && ConclusionSentence(certainty.Answers) is { Length: > 0 } sentence ? conclusion.TrimEnd() + " " + sentence : conclusion;

    private static string QuestionName(int number) => number >= 1 && number <= Ordinals.Length ? $"the {Ordinals[number - 1]} question" : $"question {number}";

    private static string Because(CertaintyAssessment a, string subject, CertaintyWords words)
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
            return $", because {rests}{(said.Count == 0 || n == 0 ? "" : ", which " + Join(said))}";
        }
        var parts = new List<string>();
        if (serious.Any(d => d.Domain == Adequacy)) parts.Add($"{subject} rests on only {Count(n, words)}");
        if (Design(a, n, words) is { } design) parts.Add(design);
        foreach (var group in concerns.GroupBy(d => string.Join(",", d.Sources.OrderBy(r => r))))
        {
            int k = group.First().Sources.Count;
            string who = k >= n ? (n == 2 ? $"both of its {words.Sources}" : $"all of its {Count(n, words)}") : $"{Number(k)} of its {Count(n, words)}";
            parts.Add($"{who} {Join(group.Select(d => k == 1 ? Singular(Of(d.Domain)) : Plural(Of(d.Domain))).ToList())}");
        }
        return parts.Count == 0 ? "" : ", because " + Join(parts);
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
