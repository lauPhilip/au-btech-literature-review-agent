using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

/// <summary>The discussion, written from the finished theme subsections.</summary>
public static partial class ReviewWriter
{
    /// <summary>
    /// The discussion, written from the theme subsections, with the research questions when there are any; empty when it
    /// cannot be written. A finding ends with its citation, and an uncited sentence, the review's own reading, is sent
    /// back once when it reports a finding (<see cref="UncitedAttribution"/>); one that still does after the last try is
    /// dropped in code (issue #936).
    /// </summary>
    public static async Task<string> WriteDiscussionAsync(IChatCompletionService chat, WritingProfile profile, string topic, string goal,
        IReadOnlyList<SynthesisSection> sections, ReviewEvidence evidence, int referenceCount, Action<string>? warn = null,
        IReadOnlyList<string>? questions = null) =>
        (await WriteDiscussionCoreAsync(chat, profile, topic, goal, sections, evidence, referenceCount, warn, questions, answer: false, unanswered: null)).Text;

    /// <summary>
    /// The discussion and, first, the answers to the research questions it builds on, from one call (issue #446). The answers
    /// get the checks the closing step made on them (<see cref="AnswersProblem"/>); a question no evidence bears on
    /// (<paramref name="unanswered"/>, e.g. "RQ2") is answered in code. Without questions the prompt is exactly the one
    /// <see cref="WriteDiscussionAsync"/> sends, and the answers are null.
    /// </summary>
    public static Task<DiscussionWithAnswers> WriteDiscussionAndAnswersAsync(IChatCompletionService chat, WritingProfile profile, string topic, string goal,
        IReadOnlyList<SynthesisSection> sections, ReviewEvidence evidence, int referenceCount, Action<string>? warn,
        IReadOnlyList<string>? questions, IReadOnlyCollection<string>? unanswered) =>
        WriteDiscussionCoreAsync(chat, profile, topic, goal, sections, evidence, referenceCount, warn, questions, answer: true, unanswered);

    private static async Task<DiscussionWithAnswers> WriteDiscussionCoreAsync(IChatCompletionService chat, WritingProfile profile, string topic, string goal,
        IReadOnlyList<SynthesisSection> sections, ReviewEvidence evidence, int referenceCount, Action<string>? warn,
        IReadOnlyList<string>? questions, bool answer, IReadOnlyCollection<string>? unanswered)
    {
        var all = questions ?? Array.Empty<string>();
        var asked = answer ? AnsweredByModel(all, unanswered, profile) : new List<(string Id, string Text)>();
        string answersField = asked.Count == 0 ? "" : $"\"answers\":[\"answer to {asked[0].Id}\"],";
        int paragraphs = Math.Clamp(2 + sections.Count / 2, 3, 6);
        string synthesis = string.Join("\n\n", sections.Select(x => $"### {x.Heading}\n{x.Text}"));
        // Issue #847: the answers are held to the certainty rated for them, and a cause is not claimed from designs that cannot show it.
        var askedIds = asked.Select(q => q.Id).ToList();
        string certaintyBlock = asked.Count == 0 ? "" : CertaintyBlock(evidence.AnswerCertainty);
        string strengthRule = asked.Count == 0 ? "" : ClaimStrengthRule(evidence.AnswerCertainty, "the text");
        string designRule = DesignClaimRule(evidence.DesignsKnown, profile) is { Length: > 0 } onDesign ? " " + onDesign : "";
        string reviewsRule = asked.Count == 0 ? "" : AnswerReviewsRule(evidence, profile) + OneSourceRule(evidence, profile); // issues #950 and #962
        bool answersSent = false;
        string? AnswersOnce(IReadOnlyList<string>? given)
        {
            if (answersSent || AnswerStrengthProblem(given, askedIds, evidence.AnswerCertainty) is not { } problem) return null;
            answersSent = true;
            return problem;
        }
        var causeFromSurveys = SendBackOnce(t => DesignClaimProblem(t, evidence.CannotShowCause, "the discussion"));
        var uncitedFinding = SendBackOnce(t => UncitedAttribution(t ?? "", evidence.BaseFacts));
        var stockPhrase = SendBackOnce(t => StockPhraseProblem(t, "the discussion"));
        string prompt = $$"""
            You are writing {{profile.DiscussionSection}} of {{profile.Review}} whose results are reported theme by theme below.

            {{AimBlock(goal, questions, profile)}}
            PRIMARY TOPIC: "{{topic}}"
            {{PromptSafety.ReviewerInputNotice}}

            REFERENCE LIST (cite ONLY these numbers):
            {{evidence.ReferenceLines()}}

            FACTS ABOUT THE EVIDENCE BASE ({{profile.BaseFactsFrom}}; use them wherever you describe the {{profile.Sources}} or how they were studied, and do not change them):
            {{evidence.BaseFacts}}{{LeftOutBlock(evidence, profile)}}{{certaintyBlock}}

            RESULTS BY THEME:
            {{synthesis}}

            REQUIREMENTS:
            1. Write about {{paragraphs}} paragraphs, separated by a blank line: {{profile.DiscussionParts}} {{EachPartOnceRule}}
            2. Interpret, do not repeat the results. {{ReadingNotRetellingRule(profile)}} Ground every claim in the results above. {{VerifiedFigureRule(profile)}} {{EvidenceThenReadingRule(profile)}} {{ClaimPerCitationRule(profile)}} {{OwnCountRule}}{{designRule}}{{EarlierReviewsRule(evidence)}}{{ThinEvidenceRule(evidence, profile)}} {{StockPhraseRule}}
            3. Do not invent numbers, statistics or {{profile.Sources}}.
            4. {{ReadingBasisRule(profile)}}{{AnswersRule(all, asked, profile)}}{{reviewsRule}}{{strengthRule}}
            {{ProseCleaner.PlainProseRule}}
            Respond ONLY with a valid minified JSON object:
            {{{answersField}}"text":"the discussion with inline [n] citations"}
            """;
        try
        {
            var reply = await LlmJson.GetAsync<DiscussionAnswer>(chat, prompt, LlmJson.JsonMode(0.3), WithSoftGuards<DiscussionAnswer>(a =>
            {
                if (string.IsNullOrWhiteSpace(a.Text)) return "text must not be empty.";
                var outside = ThematicSynthesis.CitedIn(a.Text).Where(r => r < 1 || r > referenceCount).ToList();
                if (outside.Count > 0) return $"citation numbers {string.Join(", ", outside)} are not in the reference list.";
                if (LeftOutCited(a.Text, evidence) is { } leftOut) return leftOut;
                if (ReadingBasisSentence(a.Text) is { } basis) return ReadingBasisProblem(basis, profile);
                if (OwnCountCited(a.Text, evidence.BaseFacts, synthesis) is { } own)
                    return $"\"{own}\" states this review's own count and carries a citation; the review's own counts take no citation.";
                return asked.Count == 0 ? null : AnswersProblem(a.Answers, asked.Count, evidence, synthesis, referenceCount, profile);
            }, "discussion call", warn, FigureSendBacks,
                // Issue #936: soft and first, so it is still sent back before the others; a sentence that still reads as a
                // finding is dropped in code below, and the discussion is never lost to one uncited sentence.
                (a => uncitedFinding(a.Text), "an uncited sentence that reads as a finding"),
                // Issue #967: only when the themes rest on one study; an uncited sentence that still overclaims is dropped below.
                (a => ThinOverclaimProblem(a.Text, evidence, "the discussion"), "a claim stronger than one study carries"),
                (a => FigurePlacementProblem(synthesis, evidence.BaseFacts,
                    (a.Answers ?? new()).Select((t, i) => ($"answer {i + 1}", t ?? "")).Append(("the discussion", a.Text!)).ToList()), "a repeated result figure"),
                // Issue #572: soft, sharing the figure guard's budget, so a discussion is never lost to it; an uncited claim
                // of agreement that is left is taken out in code below.
                (a => DiscussionReadingProblem(a.Text!, sections.Select(x => x.Text), evidence) ?? (a.Answers ?? new()).Select(t => UnquantifiedFindingProblem(t, evidence)).FirstOrDefault(p => p != null),
                    "a retold result, an agreement the results do not show or a result without its figures"),
                // Issue #807: soft, so the discussion is never lost to it.
                (a => OwnReadingCitedProblem(a.Text, "the discussion") ?? UnknownThemeNamedProblem(a.Text, evidence.Themes.Select(t => t.Name), "the discussion"),
                    "the review's own reading cited to one study, or a theme that is not one of the review's"),
                // Issue #950: soft; a marker still left as a subject is named in code by the prose clean-up ("Study [7] shows").
                (a => (a.Answers ?? new()).Select((t, i) => MarkerSubjectProblem(t, $"answer {i + 1}", profile)).FirstOrDefault(p => p != null)
                    ?? MarkerSubjectProblem(a.Text, "the discussion", profile), "a citation used as a sentence's subject"),
                (a => OneSourceAnswerProblem(a.Answers, evidence, profile), "an answer that states one source's result as true of the field"), // issue #962
                (a => AnswerFigureProblem(a.Answers, profile), "a figure without what it measures, or a plural for one source"), // issue #1009
                // Issue #742: soft and last, so the other checks get the budget first; a sentence still over the rule is
                // split in code below, and the discussion is never lost to a citation count.
                (a => CitationLoadProblem(string.Join("\n", (a.Answers ?? new()).Append(a.Text))), LoadSendBack),
                // Issue #847: sent back once each; text that still breaks them is kept, and the notes below say so.
                (a => AnswersOnce(a.Answers), "an answer stronger than the certainty of its evidence"),
                (a => causeFromSurveys(a.Text), "a cause claimed from cross-sectional, qualitative or case-study designs"),
                (a => stockPhrase(a.Text), "a stock phrase of model-written text")),
                // Issue #723: one try more than the soft budget, so a hard problem that comes after both soft send-backs
                // still gets a repair instead of failing the discussion.
                repairAttempts: FigureSendBacks + 1);
            var splits = new List<string>();
            string text = OneLimitationsParagraph(MethodsSectionWriter.StripMarkdownEmphasis(SplitOverCited(reply.Text!.Trim(), "the discussion", splits)), out string? merged);
            if (merged != null) warn?.Invoke(merged);
            if (reply.Answers != null) reply.Answers = reply.Answers.Select((t, i) => SplitOverCited(t, $"answer {i + 1}", splits)).ToList();
            if (AnswerStrengthProblem(reply.Answers, askedIds, evidence.AnswerCertainty) is { } stillStrong)
                warn?.Invoke($"The answers were kept although one still claims more than its certainty allows: {stillStrong}");
            if (DesignClaimProblem(reply.Text, evidence.CannotShowCause, "the discussion") is { } stillCause)
                warn?.Invoke($"The discussion was kept although a sentence still states cause from designs that cannot show it: {stillCause}");
            if (StockPhraseProblem(text, "the discussion") is { } stillStock)
                warn?.Invoke($"The discussion was kept although a sentence still uses a stock phrase: {stillStock}");
            foreach (var split in splits) warn?.Invoke(split);
            text = WithoutUncitedAgreement(text, out string? agreement);
            if (agreement != null) warn?.Invoke(agreement);
            var uncited = new List<string>();
            text = DropUncitedAttribution(text, evidence.BaseFacts, "the discussion", uncited);
            text = DropThinOverclaims(text, evidence, "the discussion", uncited);
            foreach (var note in uncited) warn?.Invoke(note);
            return new DiscussionWithAnswers(text, answer && all.Count > 0 ? AllAnswers(all, asked, reply.Answers ?? new(), profile) : null);
        }
        catch (Exception ex)
        {
            warn?.Invoke($"Discussion could not be written: {ex.Message}");
            return new DiscussionWithAnswers("", null);
        }
    }

    /// <summary>
    /// The prompt rule that asks for each part of the discussion once (issue #248): in a live run the last two
    /// paragraphs both described the limitations in nearly the same words.
    /// </summary>
    public const string EachPartOnceRule =
        "Write each part once, in the order given: a part may take more than one paragraph, but no later paragraph comes back to a part already written or says its points again.";

    private static readonly Regex LimitationsOpening = new(@"\b(?:limitations?|caveats?|shortcomings?)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// The discussion with its limitations in one paragraph (issue #248). A paragraph whose first sentence speaks of
    /// limitations is a limitations paragraph; when there are several, they become one, in the place of the first,
    /// and a sentence that says again what an earlier one said (most of its words are the same, and it cites nothing the
    /// earlier one does not) is left out, so no citation is lost. Nothing
    /// else changes. <paramref name="note"/> says what was merged and dropped, for the run's files, or is null when
    /// nothing was. Public for unit tests.
    /// </summary>
    public static string OneLimitationsParagraph(string text, out string? note)
    {
        note = null;
        var paragraphs = Regex.Split(text.Trim(), @"\n\s*\n").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        var limits = paragraphs.Select((p, i) => (p, i))
            .Where(x => CitationSupportChecker.SplitSentences(x.p).FirstOrDefault() is { } first && LimitationsOpening.IsMatch(first))
            .Select(x => x.i).ToList();
        if (limits.Count < 2) return text;

        var kept = CitationSupportChecker.SplitSentences(paragraphs[limits[0]]).ToList();
        var dropped = new List<string>();
        foreach (var sentence in limits.Skip(1).SelectMany(i => CitationSupportChecker.SplitSentences(paragraphs[i])))
            (kept.Any(k => SaysAgain(sentence, k) && ThematicSynthesis.CitedIn(sentence).All(ThematicSynthesis.CitedIn(k).Contains)) ? dropped : kept).Add(sentence);
        paragraphs[limits[0]] = string.Join(" ", kept);
        foreach (int i in limits.Skip(1).Reverse()) paragraphs.RemoveAt(i);
        note = $"The discussion described the limitations in {limits.Count} paragraphs; they were merged into one in code" +
               (dropped.Count == 0 ? "." : $", and {dropped.Count} sentence{(dropped.Count == 1 ? "" : "s")} that said again what an earlier one said {(dropped.Count == 1 ? "was" : "were")} left out: " +
                string.Join(" ", dropped.Select(d => $"\"{d}\"")));
        return string.Join("\n\n", paragraphs);
    }

    private static readonly HashSet<string> RepeatIgnoredWords = new(StringComparer.Ordinal)
        { "this", "that", "these", "those", "which", "with", "from", "were", "have", "been", "their", "they", "also", "more", "most", "such", "into", "than", "only", "both", "each", "some" };

    /// <summary>
    /// Whether a sentence says again what an earlier one said: of their words of four letters or more (common words and
    /// citation markers left out), the shared ones are at least 60 % of the shorter sentence's and half of the longer's.
    /// </summary>
    private static bool SaysAgain(string sentence, string earlier)
    {
        static HashSet<string> Words(string s) => Regex.Matches(Regex.Replace(s, @"\[[^\]]*\]", ""), @"\p{L}{4,}")
            .Select(m => m.Value.ToLowerInvariant()).Where(w => !RepeatIgnoredWords.Contains(w)).ToHashSet();
        var a = Words(sentence);
        var b = Words(earlier);
        if (a.Count == 0 || b.Count == 0) return false;
        int shared = a.Count(b.Contains);
        return shared * 5 >= Math.Min(a.Count, b.Count) * 3 && shared * 2 >= Math.Max(a.Count, b.Count);
    }

    /// <summary>
    /// The sources the synthesis left out of every theme, for the discussion and the closing sections (issue #166), so
    /// they do not lean on a study the review itself set aside. Empty when none was left out, so the prompt is as before.
    /// </summary>
    public static string LeftOutBlock(ReviewEvidence evidence, WritingProfile profile) => evidence.LeftOut.Count == 0 ? "" : $"""


        {profile.Sources.ToUpperInvariant()} LEFT OUT OF THE THEMES (in the reference list, but the synthesis did not use them; do not cite them as evidence for any claim):
        {string.Join("\n", evidence.LeftOut.Select(u => $"[{u.Reference}] {u.Reason}"))}
        """;

    /// <summary>
    /// Why a text that cites a source left out of the themes cannot be used, or null (issue #166). Public for unit tests.
    /// </summary>
    public static string? LeftOutCited(string text, ReviewEvidence evidence)
    {
        if (evidence.LeftOut.Count == 0) return null;
        var cited = ThematicSynthesis.CitedIn(text);
        var used = evidence.LeftOut.Where(u => cited.Contains(u.Reference)).Select(u => $"[{u.Reference}]").ToList();
        return used.Count == 0 ? null
            : $"it cites {string.Join(", ", used)}, which the synthesis left out of the themes; do not use {(used.Count == 1 ? "it" : "them")} as evidence.";
    }

    /// <summary>
    /// The prompt rule on what the review read each source from (issue #167): that is the review's reading, not the
    /// source's method, and how many were read in full is said once, by the limitations the code writes.
    /// </summary>
    public static string ReadingBasisRule(WritingProfile profile) =>
        $"What a {profile.Source} was read from (its full text or only its abstract) is what this review read, not part of the {profile.Source}'s method: never describe it as the {profile.Source}'s method or design, and do not say how many {profile.Sources} were read in full text or from the abstract only. The limitations of this review say that once; do not repeat it.";

    private static readonly Regex ReadingBasis = new(
        @"\b(?:full[- ]?texts?|abstracts?)\s+(?:was|were|is|are)\s+(?:only\s+)?(?:read|available|retrieved|obtained|used)\b" +
        @"|\b(?:read|retrieved|assessed|evaluated|appraised|analy[sz]ed|examined|reviewed)\s+(?:(?:only|solely|just)\s+)?(?:in\s+full\b|(?:through|from|via|using|on)\s+(?:the\s+|their\s+|its\s+)?(?:full[- ]?texts?|abstracts?)\b)" +
        @"|\bfull[- ]?text\s+(?:analysis|reading)\b|\babstracts?[- ]only\b|\bonly\s+(?:the\s+|their\s+|its\s+)?abstracts?\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// The first sentence without a citation that says what this review read its sources from, or null (issue #167). A
    /// cited sentence is a source's claim, for example about full-text screening, and is left alone. Public for unit tests.
    /// </summary>
    public static string? ReadingBasisSentence(string text) =>
        CitationSupportChecker.SplitSentences(text ?? "").FirstOrDefault(s => ThematicSynthesis.CitedIn(s).Count == 0 && ReadingBasis.IsMatch(s));

    /// <summary>The message that sends back a text with such a sentence.</summary>
    public static string ReadingBasisProblem(string sentence, WritingProfile profile) =>
        $"\"{sentence.Trim()}\" says what this review read the {profile.Sources} from; the limitations of this review say that once, so leave it out, and never present it as a {profile.Source}'s method.";

    /// <summary>
    /// The prompt rule on earlier reviews (issue #850): where the run included reviews of other studies, the discussion says how
    /// this review's findings agree or disagree with them and cites them as earlier reviews, never as primary evidence. Empty
    /// when the run found none, so the prompt is as before.
    /// </summary>
    public static string EarlierReviewsRule(ReviewEvidence evidence)
    {
        if (evidence.SecondaryStudies.Count == 0) return "";
        string list = string.Join(", ", evidence.SecondaryStudies.OrderBy(s => s.Key).Select(s => $"[{s.Key}] ({s.Value})"));
        return $" Some of the studies are themselves reviews of other studies, earlier reviews: {list}. Say in one or two sentences how this review's findings agree or disagree with them, from what the results above report of them, and name each as an earlier review (for example \"an earlier systematic review [n] reached the same view\"); never cite one as primary evidence for a finding of this review. Keep to the rule on references per sentence.";
    }
}
