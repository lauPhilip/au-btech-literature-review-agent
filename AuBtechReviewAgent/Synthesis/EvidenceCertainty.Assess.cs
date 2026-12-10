using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The certainty of the evidence behind each answer to a research question, rated in code with no model call. The rule
// is inspired by GRADE-CERQual and GRADE but is an automated approximation, not a formal assessment made by people: it
// starts at a level set by how many of the sources whose design was read are empirical (a source with no text is named
// and left out of that count, issue #1198): high when at least 90 % are, so one position paper among 42 studies no
// longer lowers the start (Lau's decision of 9 December 2026, #1440, docs/decisions/0030), moderate when at least half
// are. It then lowers it one level for each serious concern (methodological limitations, reading from the abstract
// only, coherence, adequacy of data, relevance), to very low at most. A domain is a serious concern when more than the rule's share of the sources is affected, and reading from the
// abstract only already when the share is reached: Lau decided on 8 December 2026 that two of four sources read from the
// abstract only lower the rating (#1303, docs/decisions/). Adequacy of data is a serious concern when an answer rests on
// three sources or fewer (FewSources; Lau's decision of 10 December 2026, #1450, docs/decisions/0031), so a few
// descriptive surveys no longer carry a high rating; the sensitivity check still counts against FewestSources. Every concern names
// its reason and its sources, and each count gets its own words (run b0ead76c wrote "All one study are empirical.",
// issue #963). The sources behind an answer are those it cites and those of the themes mapped to its question, in
// number order. Coherence comes from the second, independent coding of the quotes: a source whose place in a theme of
// the question the two codings disagree on does not fit the answer's evidence cleanly. Relevance comes from the
// questions the codes name: a source none of whose codes bears on the question is indirect evidence for it. A
// sensitivity check counts what an answer still rests on without the sources read from the abstract only and without
// those that fail their appraisal. The table shows the answer's first sentence, at most 25 words; a longer one ends at its
// last clause boundary (a comma, semicolon, colon or dash) within the limit, or failing that before the last phrase that
// opens with a small word ("for a RAG"), so it never stops mid-phrase (#1147). The full answers are printed in the results.
public static partial class EvidenceCertainty
{
    public const string Limitations = "Methodological limitations";
    public const string AbstractOnly = "Read from the abstract only";
    public const string Coherence = "Coherence";
    public const string Adequacy = "Adequacy of data";
    public const string Relevance = "Relevance";

    public const string NoConcern = "no serious concern";
    public const string Serious = "serious concern";
    public const string NotAssessed = "not assessed";

    public static List<int> SourcesBehind(CertaintyQuestion q) =>
        q.Cited.Concat(q.Themes.SelectMany(t => t.Sources)).Distinct().OrderBy(r => r).ToList();

    public static List<CertaintyAssessment> Assess(IEnumerable<CertaintyQuestion> questions, IReadOnlyCollection<CertaintySource> sources,
        CertaintyRule? rule = null, CertaintyWords? words = null) =>
        questions.OrderBy(q => q.Number).Select(q => Assess(q, sources, rule ?? CertaintyRule.Default, words ?? CertaintyWords.Systematic)).ToList();

    public static CertaintyAssessment Assess(CertaintyQuestion q, IReadOnlyCollection<CertaintySource> sources, CertaintyRule rule, CertaintyWords words)
    {
        var behind = SourcesBehind(q);
        string brief = AnswerInBrief(q.Answer);
        if (q.NotRated != null || behind.Count == 0)
        {
            string why = q.NotRated ?? $"The answer cites no {words.Source} and no theme is mapped to the question, so there is no evidence to rate.";
            return new CertaintyAssessment
            {
                Number = q.Number, Question = q.Question, AnswerInBrief = brief, NotRated = why,
                Phrase = "(certainty not rated: no evidence bears on this question)",
                SensitivitySentence = "There is no evidence behind the answer to leave out.",
            };
        }
        var byRef = sources.GroupBy(s => s.Reference).ToDictionary(g => g.Key, g => g.First());
        CertaintySource Of(int r) => byRef.TryGetValue(r, out var s) ? s : new CertaintySource(r, false, false, false, null);
        var studies = behind.Select(Of).ToList();
        int n = studies.Count;

        var read = studies.Where(s => s.DesignRead).ToList();
        var unread = studies.Where(s => !s.DesignRead).Select(s => s.Reference).ToList();
        int m = read.Count;
        string readWord = unread.Count > 0 ? " read" : "";
        var notEmpirical = read.Where(s => !s.Empirical).Select(s => s.Reference).ToList();
        int empirical = m - notEmpirical.Count;
        var start = m == 0 ? CertaintyLevel.Low : notEmpirical.Count == 0 || empirical >= rule.HighStartShare * m - 1e-9 ? CertaintyLevel.High
            : empirical >= rule.ModerateStartShare * m ? CertaintyLevel.Moderate : CertaintyLevel.Low;
        string kinds = notEmpirical.Count == 1 ? "a position paper, system description or review" : "position papers, system descriptions or reviews";
        string startReason = m == 0
            ? $"No {words.Source} behind the answer had a text its design could be read from, so the rating starts at low."
            : notEmpirical.Count == 0
            ? m == 1 ? $"The one {words.Source}{readWord} is empirical." : m == 2 ? $"Both {words.Sources}{readWord} are empirical." : $"All {Count(m, words)}{readWord} are empirical."
            : empirical == 0
                ? m == 1 ? $"The one {words.Source}{readWord}, {Refs(notEmpirical)}, is not empirical ({kinds})."
                : $"{(m == 2 ? $"Neither {words.Source} is" : $"None of the {Count(m, words)} is")} empirical; {Refs(notEmpirical)} are {kinds}."
            : $"{Cap(Number(empirical))} of the {Count(m, words)}{readWord} {(empirical == 1 ? "is" : "are")} empirical; {Refs(notEmpirical)} {(notEmpirical.Count == 1 ? "is" : "are")} not (position papers, system descriptions or reviews)" +
              (start == CertaintyLevel.High ? $", {Percent(1 - rule.HighStartShare)} of them or fewer, so the rating still starts at high." : ".");
        if (unread.Count > 0 && m > 0)
            startReason += $" {Cap(Count(unread.Count, words))} had no text to read a design from ({Refs(unread)}) and {(unread.Count == 1 ? "is" : "are")} left out of this count.";

        var domains = new List<CertaintyDomain>
        {
            ShareDomain(Limitations, studies.Where(s => s.FailsAppraisal).Select(s => s.Reference).ToList(), n, rule, words,
                k => $"fail{(k == 1 ? "s" : "")} more than half of {(k == 1 ? "its" : "their")} {words.Appraisal} criteria",
                $"No {words.Source} behind the answer fails more than half of its {words.Appraisal} criteria (an answer of can't tell counts as not met)."),
            ShareDomain(AbstractOnly, studies.Where(s => s.AbstractOnly).Select(s => s.Reference).ToList(), n, rule, words,
                k => $"{(k == 1 ? "was" : "were")} read from the abstract only", $"Every {words.Source} behind the answer was read in full text.", atShare: true),
            CoherenceDomain(q.Id, q.Contested, behind, n, rule, words),
            AdequacyDomain(behind, rule, words),
            RelevanceDomain(q.Id, studies, rule, words),
        };
        int concerns = domains.Count(d => d.Concern == Serious);
        var overall = (CertaintyLevel)Math.Max((int)CertaintyLevel.VeryLow, (int)start - concerns * rule.LevelsPerConcern);
        var sensitivity = new List<SensitivityCheck>
        {
            Without(AbstractOnly.ToLowerInvariant(), studies.Where(s => s.AbstractOnly).Select(s => s.Reference), behind, q.Themes),
            Without($"fails more than half of the {words.Appraisal} criteria", studies.Where(s => s.FailsAppraisal).Select(s => s.Reference), behind, q.Themes),
        };
        return new CertaintyAssessment
        {
            Number = q.Number, Question = q.Question, AnswerInBrief = brief, Sources = behind,
            Secondary = studies.Where(s => s.Secondary).Select(s => s.Reference).ToList(),
            Start = Word(start), StartReason = startReason, NotEmpirical = notEmpirical, Domains = domains, Overall = Word(overall),
            Phrase = Phrase(overall, n, notEmpirical.Count, domains, words),
            Sensitivity = sensitivity, SensitivitySentence = SensitivitySentence(sensitivity, words),
        };
    }

    private static CertaintyDomain ShareDomain(string name, List<int> affected, int n, CertaintyRule rule, CertaintyWords words, Func<int, string> what, string none,
        bool atShare = false)
    {
        if (affected.Count == 0) return new CertaintyDomain { Domain = name, Concern = NoConcern, Reason = none };
        bool serious = atShare ? affected.Count >= rule.ConcernShare * n : affected.Count > rule.ConcernShare * n;
        string share = Percent(rule.ConcernShare);
        string reason = $"{Cap(Number(affected.Count))} of the {Count(n, words)} ({Refs(affected)}) {what(affected.Count)}"
            + (atShare ? (serious ? $", {share} of them or more." : $", fewer than {share} of them.")
                : serious ? $", more than {share} of them." : $", not more than {share} of them.");
        return new CertaintyDomain { Domain = name, Concern = serious ? Serious : NoConcern, Reason = reason, Sources = affected };
    }

    private static CertaintyDomain CoherenceDomain(string id, IReadOnlyList<int>? contested, List<int> behind, int n, CertaintyRule rule, CertaintyWords words)
    {
        if (contested == null)
            return new CertaintyDomain { Domain = Coherence, Concern = NotAssessed, Reason = $"The run has no second, independent coding of the {words.Sources}' quotes, so coherence is not rated and lowers nothing." };
        var affected = contested.Where(behind.Contains).Distinct().OrderBy(r => r).ToList();
        return ShareDomain(Coherence, affected, n, rule, words,
            k => $"{(k == 1 ? "was" : "were")} placed in a theme of {id} by only one of two independent codings of {(k == 1 ? "its" : "their")} quotes",
            $"Two independent codings of the quotes agree on where every {words.Source} behind the answer belongs among the themes of {id}.");
    }

    private static CertaintyDomain AdequacyDomain(List<int> behind, CertaintyRule rule, CertaintyWords words)
    {
        bool serious = behind.Count <= rule.FewSources;
        string reason = serious
            ? $"The answer rests on {Count(behind.Count, words)} ({Refs(behind)}), {Number(rule.FewSources)} or fewer."
            : $"The answer rests on {Count(behind.Count, words)}.";
        return new CertaintyDomain { Domain = Adequacy, Concern = serious ? Serious : NoConcern, Reason = reason, Sources = serious ? behind : new() };
    }

    private static CertaintyDomain RelevanceDomain(string id, List<CertaintySource> studies, CertaintyRule rule, CertaintyWords words)
    {
        var tagged = studies.Where(s => s.Questions != null).ToList();
        if (tagged.Count == 0)
            return new CertaintyDomain { Domain = Relevance, Concern = NotAssessed, Reason = "No code names the question it bears on, so relevance is not rated and lowers nothing." };
        var indirect = tagged.Where(s => !s.Questions!.Contains(id, StringComparer.OrdinalIgnoreCase)).Select(s => s.Reference).ToList();
        return ShareDomain(Relevance, indirect, studies.Count, rule, words,
            k => $"{(k == 1 ? "has" : "have")} no code that bears on {id}", $"Every {words.Source} behind the answer has a code that bears on {id}.");
    }

    private static SensitivityCheck Without(string leavesOut, IEnumerable<int> removed, List<int> behind, IReadOnlyList<CertaintyTheme> themes)
    {
        var gone = removed.Where(behind.Contains).Distinct().OrderBy(r => r).ToList();
        return new SensitivityCheck
        {
            LeavesOut = leavesOut,
            Removed = gone,
            Remaining = behind.Except(gone).ToList(),
            ThemesWithout = gone.Count == 0 ? new() : themes.Where(t => t.Sources.Count > 0 && t.Sources.All(gone.Contains)).Select(t => $"{t.Id} ({t.Name})").ToList(),
        };
    }

    public const int BriefWords = 25;

    private static readonly HashSet<string> DanglingWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "and", "or", "but", "of", "for", "to", "in", "on", "at", "by", "with", "from", "versus", "vs.",
        "than", "as", "that", "which", "while", "whereas", "its", "their", "is", "are", "was", "were",
    };

    public static string AnswerInBrief(string answer)
    {
        string first = CitationSupportChecker.SplitSentences(answer ?? "").FirstOrDefault()?.Trim() ?? "";
        var w = first.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (w.Length <= BriefWords) return first;
        bool InMarker(int i) => w.Take(i + 1).Sum(x => x.Count(c => c == '[') - x.Count(c => c == ']')) > 0;
        bool EndsClause(int i) => (w[i].EndsWith(',') || w[i].EndsWith(';') || w[i].EndsWith(':') || (i + 1 < w.Length && w[i + 1] is "—" or "–")) && !InMarker(i);
        int clause = Enumerable.Range(0, BriefWords).LastOrDefault(i => i >= BriefWords / 3 && EndsClause(i), -1);
        int phrase = Enumerable.Range(0, BriefWords).LastOrDefault(i => i >= BriefWords / 3 && DanglingWords.Contains(w[i]), -1);
        int keep = clause >= 0 ? clause + 1 : phrase >= 0 ? phrase : BriefWords;
        while (clause < 0 && keep > 1 && DanglingWords.Contains(w[keep - 1])) keep--;
        return string.Join(" ", w.Take(keep)).TrimEnd(',', ';', ':') + " …";
    }

    public static string Word(CertaintyLevel level) => level switch
    {
        CertaintyLevel.High => "high", CertaintyLevel.Moderate => "moderate", CertaintyLevel.Low => "low", _ => "very low",
    };
}
