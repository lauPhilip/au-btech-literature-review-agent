using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The discussion, written from the finished theme subsections, and with it the answers to the research questions it
// builds on, from one call (issue #446). Without questions the prompt is the plain discussion prompt and the answers
// are null; a question no evidence bears on ("RQ2") is answered in code. The answers get the checks the closing step
// makes on them, are held to the certainty rated for them and claim no cause from designs that cannot show it (issue
// #847). Earlier reviews in the run are compared with and cited as reviews, never as primary evidence (issue #850), and
// an earlier review that is a source of a theme is not set against that theme, its own source (#1172), and
// an answer does not state one source's result as true of the field (issues #950 and #962).
//
// A finding ends with its citation; an uncited sentence is the review's own reading. The soft checks share the figure
// guard's budget, so the discussion is never lost to them, and come in a fixed order. The check for an uncited sentence
// that reads as a finding comes first, so it is still sent back before the others, and one that still does after the
// last try is dropped in code (issue #936). Then come a claim stronger than one study carries, when the themes rest on
// one study (issue #967, dropped in code when uncited); a repeated result figure; a retold result or an agreement the
// results do not show (issue #572, an uncited claim of agreement is taken out in code); the review's own reading cited
// to one study or a theme that is not the review's (issue #807); a citation as a sentence's subject (issue #950, named
// in code by the prose clean-up, "Study [7] shows"); one source's result stated as true of the field (issue #962); and
// a figure without what it measures (issue #1009); a certainty level the answers do not all have (issue #1337, dropped
// in code when uncited, as an exact repeat of an earlier sentence is). A reading that names a connection without saying
// what it is ("This complements the other themes.") is sent back once, and left out in code if still there (issue #1469,
// ReviewWriter.EmptyReading.cs). The citation load comes last, so the others get the budget first; a
// sentence still over the rule is split in code (issue #742). The answers keep that rule outside the budget: an answer
// over it is sent back on every try but the last, and answers still over it after the split are not kept, so the closing
// call writes them (issue #1127, ReviewWriter.AnswerLoad.cs). The answers' certainty, a cause from surveys, stock
// phrases and an answer that reports a review's finding as its own (issue #1361) are sent back once each, and text that still breaks them is kept with a note (issue #847). The call gets one
// try more than the soft budget, so a hard problem after both soft send-backs still gets a repair (issue #723). The
// prompt lists the result figures the themes give, theme by theme (PlacedFigures, issue #1128), so the call knows which
// figures have one place left after the results; the list is left out when the themes give none.
//
// Each part of the discussion comes once (issue #248): in a live run the last two paragraphs both described the
// limitations. Several limitations paragraphs (a paragraph whose first sentence speaks of limitations) become one, in
// the place of the first, and a sentence that says again what an earlier one said is left out when it cites nothing the
// earlier one does not, so no citation is lost. A sentence repeats another when, of their words of four letters or more
// (common words and markers left out), the shared ones are at least 60 % of the shorter sentence's and half of the
// longer's; the note says what was merged and dropped.
//
// The discussion and the closing sections do not lean on a source the synthesis left out of every theme (issue #166).
// What the review read each source from is the review's reading, not the source's method, and how many were read in
// full is said once, by the limitations the code writes (issue #167); an uncited sentence that says it is sent back,
// while a cited one is a source's claim. Rules are empty when they do not apply, so the prompt is as before. Several
// helpers are public for unit tests.
public static partial class ReviewWriter
{
    public static async Task<string> WriteDiscussionAsync(IChatCompletionService chat, WritingProfile profile, string topic, string goal,
        IReadOnlyList<SynthesisSection> sections, ReviewEvidence evidence, int referenceCount, Action<string>? warn = null,
        IReadOnlyList<string>? questions = null) =>
        (await WriteDiscussionCoreAsync(chat, profile, topic, goal, sections, evidence, referenceCount, warn, questions, answer: false, unanswered: null)).Text;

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
        var askedIds = asked.Select(q => q.Id).ToList();
        string certaintyBlock = asked.Count == 0 ? "" : CertaintyBlock(evidence.AnswerCertainty);
        string strengthRule = asked.Count == 0 ? "" : ClaimStrengthRule(evidence.AnswerCertainty, "the text");
        string designRule = DesignClaimRule(evidence.DesignsKnown, profile) is { Length: > 0 } onDesign ? " " + onDesign : "";
        string reviewsRule = asked.Count == 0 ? "" : AnswerReviewsRule(evidence, profile) + OneSourceRule(evidence, profile);
        string placedBlock = PlacedFigures.Of(evidence.BaseFacts, sections.Select(x => (x.Heading, x.Text)))
            .Block("RESULT FIGURES THE THEMES GIVE (each may be given once more after the results: in one answer or in the discussion, never in both and never in two answers)");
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
        var emptyReading = SendBackOnce(t => EmptyReadingProblem(t, "the discussion"));
        var reviewAsOwn = SendBackOnce(t => SecondaryFindingProblem(t, evidence.SecondaryStudies, "an answer"));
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
            {{synthesis}}{{placedBlock}}

            REQUIREMENTS:
            1. Write about {{paragraphs}} paragraphs, separated by a blank line: {{profile.DiscussionParts}} {{EachPartOnceRule}}
            2. Interpret, do not repeat the results. {{ReadingNotRetellingRule(profile)}} Ground every claim in the results above. {{VerifiedFigureRule(profile)}} {{EvidenceThenReadingRule(profile)}} {{ClaimPerCitationRule(profile)}} {{OwnCountRule}}{{designRule}}{{EarlierReviewsRule(evidence)}}{{ThinEvidenceRule(evidence, profile)}} {{StockPhraseRule}}
            3. Do not invent numbers, statistics or {{profile.Sources}}.
            4. {{ReadingBasisRule(profile)}}{{AnswersRule(all, asked, profile)}}{{reviewsRule}}{{strengthRule}}
            {{ProseCleaner.PlainProseRule}}
            Respond ONLY with a valid minified JSON object:
            {{{answersField}}"text":"the discussion with inline [n] citations"}
            """;
        string? Hard(DiscussionAnswer a)
        {
            if (string.IsNullOrWhiteSpace(a.Text)) return "text must not be empty.";
            var outside = ThematicSynthesis.CitedIn(a.Text).Where(r => r < 1 || r > referenceCount).ToList();
            if (outside.Count > 0) return $"citation numbers {string.Join(", ", outside)} are not in the reference list.";
            if (LeftOutCited(a.Text, evidence) is { } leftOut) return leftOut;
            if (ReadingBasisSentence(a.Text) is { } basis) return ReadingBasisProblem(basis, profile);
            if (OwnCountCited(a.Text, evidence.BaseFacts, synthesis) is { } own)
                return $"\"{own}\" states this review's own count and carries a citation; the review's own counts take no citation.";
            return asked.Count == 0 ? null : AnswersProblem(a.Answers, asked.Count, evidence, synthesis, referenceCount, profile);
        }
        try
        {
            var reply = await LlmJson.GetAsync<DiscussionAnswer>(chat, prompt, LlmJson.JsonMode(0.3), WithAnswerLoad(WithSoftGuards<DiscussionAnswer>(Hard, "discussion call", warn, FigureSendBacks,
                (a => uncitedFinding(a.Text), "an uncited sentence that reads as a finding"),
                (a => ThinOverclaimProblem(a.Text, evidence, "the discussion"), "a claim stronger than one study carries"),
                (a => FigurePlacementProblem(synthesis, evidence.BaseFacts,
                    (a.Answers ?? new()).Select((t, i) => ($"answer {i + 1}", t ?? "")).Append(("the discussion", a.Text!)).ToList()), "a repeated result figure"),
                (a => DiscussionReadingProblem(a.Text!, sections.Select(x => x.Text), evidence) ?? (a.Answers ?? new()).Select((t, i) => UnquantifiedFindingProblem(t, evidence, FigureKeys(string.Join("\n", (a.Answers ?? new()).Where((_, j) => j != i).Append(a.Text ?? "")), evidence.BaseFacts))).FirstOrDefault(p => p != null),
                    "a retold result, an agreement the results do not show or a result without its figures"),
                (a => OwnReadingCitedProblem(a.Text, "the discussion") ?? UnknownThemeNamedProblem(a.Text, evidence.Themes.Select(t => t.Name), "the discussion"),
                    "the review's own reading cited to one study, or a theme that is not one of the review's"),
                (a => (a.Answers ?? new()).Select((t, i) => MarkerSubjectProblem(t, $"answer {i + 1}", profile)).FirstOrDefault(p => p != null)
                    ?? MarkerSubjectProblem(a.Text, "the discussion", profile), "a citation used as a sentence's subject"),
                (a => OneSourceAnswerProblem(a.Answers, evidence, profile), "an answer that states one source's result as true of the field"),
                (a => AnswerFigureProblem(a.Answers, profile), "a figure without what it measures, or a plural for one source"),
                (a => CitationLoadProblem(a.Text), LoadSendBack),
                (a => AnswersOnce(a.Answers), "an answer stronger than the certainty of its evidence"),
                (a => OneLevelForAllProblem(a.Text, evidence.AnswerCertainty, "the discussion"), "a certainty level the answers do not all have"),
                (a => (a.Answers ?? new()).Select((t, i) => CertaintyReasonProblem(t, $"answer {i + 1}")).FirstOrDefault(p => p != null) ?? CertaintyReasonProblem(a.Text, "the discussion"),
                    "a reason of its own for a certainty rating"),
                (a => causeFromSurveys(a.Text), "a cause claimed from cross-sectional, qualitative or case-study designs"),
                (a => SaidEarlierProblem(OneLimitationsParagraph(a.Text ?? "", out _), "the discussion") ?? CopiedResultsProblem(a.Text, sections.Select(x => x.Text)) ?? SettledOpenQuestionProblem(a.Text, sections.Select(x => x.Text)),
                    "a sentence said before, copied from the results, or settling what the results leave open"),
                (a => reviewAsOwn(string.Join("\n", a.Answers ?? new())), "a review's finding reported as its own"),
                (a => stockPhrase(a.Text), "a stock phrase of model-written text"),
                (a => emptyReading(a.Text), "a reading that names a connection without saying what it is")), Hard, a => asked.Count == 0 ? null : a.Answers, "discussion call", warn),
                repairAttempts: FigureSendBacks + 1);
            var splits = new List<string>();
            string text = OneLimitationsParagraph(MethodsSectionWriter.StripMarkdownEmphasis(SplitOverCited(reply.Text!.Trim(), "the discussion", splits)), out string? merged);
            if (merged != null) warn?.Invoke(merged);
            if (reply.Answers != null) reply.Answers = reply.Answers.Select((t, i) => SplitOverCited(t, $"answer {i + 1}", splits)).ToList();
            bool answersKept = asked.Count == 0 || AnswersKept(reply.Answers, "discussion call", warn);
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
            text = DropExactRepeats(DropOneLevelForAll(text, evidence.AnswerCertainty, "the discussion", uncited), "the discussion", uncited);
            text = DropEmptyConnections(DropBareRestatements(text, "the discussion", uncited), "the discussion", uncited);
            foreach (var note in uncited) warn?.Invoke(note);
            return new DiscussionWithAnswers(text, answer && all.Count > 0 && answersKept ? AllAnswers(all, asked, reply.Answers ?? new(), profile) : null);
        }
        catch (Exception ex)
        {
            warn?.Invoke($"Discussion could not be written: {ex.Message}");
            return new DiscussionWithAnswers("", null);
        }
    }

    public const string EachPartOnceRule =
        "Write each part once, in the order given: a part may take more than one paragraph, but no later paragraph comes back to a part already written or says its points again.";

    private static readonly Regex LimitationsOpening = new(@"\b(?:limitations?|caveats?|shortcomings?)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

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

    public static string LeftOutBlock(ReviewEvidence evidence, WritingProfile profile) => evidence.LeftOut.Count == 0 ? "" : $"""


        {profile.Sources.ToUpperInvariant()} LEFT OUT OF THE THEMES (in the reference list, but the synthesis did not use them; do not cite them as evidence for any claim):
        {string.Join("\n", evidence.LeftOut.Select(u => $"[{u.Reference}] {u.Reason}"))}
        """;

    public static string? LeftOutCited(string text, ReviewEvidence evidence)
    {
        if (evidence.LeftOut.Count == 0) return null;
        var cited = ThematicSynthesis.CitedIn(text);
        var used = evidence.LeftOut.Where(u => cited.Contains(u.Reference)).Select(u => $"[{u.Reference}]").ToList();
        return used.Count == 0 ? null
            : $"it cites {string.Join(", ", used)}, which the synthesis left out of the themes; do not use {(used.Count == 1 ? "it" : "them")} as evidence.";
    }

    public static string ReadingBasisRule(WritingProfile profile) =>
        $"What a {profile.Source} was read from (its full text or only its abstract) is what this review read, not part of the {profile.Source}'s method: never describe it as the {profile.Source}'s method or design, and do not say how many {profile.Sources} were read in full text or from the abstract only. The limitations of this review say that once; do not repeat it.";

    private static readonly Regex ReadingBasis = new(
        @"\b(?:full[- ]?texts?|abstracts?)\s+(?:was|were|is|are)\s+(?:only\s+)?(?:read|available|retrieved|obtained|used)\b" +
        @"|\b(?:read|retrieved|assessed|evaluated|appraised|analy[sz]ed|examined|reviewed)\s+(?:(?:only|solely|just)\s+)?(?:in\s+full\b|(?:through|from|via|using|on)\s+(?:the\s+|their\s+|its\s+)?(?:full[- ]?texts?|abstracts?)\b)" +
        @"|\bfull[- ]?text\s+(?:analysis|reading)\b|\babstracts?[- ]only\b|\bonly\s+(?:the\s+|their\s+|its\s+)?abstracts?\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? ReadingBasisSentence(string text) =>
        CitationSupportChecker.SplitSentences(text ?? "").FirstOrDefault(s => ThematicSynthesis.CitedIn(s).Count == 0 && ReadingBasis.IsMatch(s));

    public static string ReadingBasisProblem(string sentence, WritingProfile profile) =>
        $"\"{sentence.Trim()}\" says what this review read the {profile.Sources} from; the limitations of this review say that once, so leave it out, and never present it as a {profile.Source}'s method.";

    public static string EarlierReviewsRule(ReviewEvidence evidence)
    {
        if (evidence.SecondaryStudies.Count == 0) return "";
        string list = string.Join(", ", evidence.SecondaryStudies.OrderBy(s => s.Key).Select(s => $"[{s.Key}] ({s.Value})"));
        var feeds = evidence.SecondaryStudies.Keys.OrderBy(r => r)
            .Select(r => (Ref: r, Themes: evidence.Themes.Where(t => t.Sources.Contains(r)).Select(t => $"\"{t.Name}\"").ToList()))
            .Where(x => x.Themes.Count > 0)
            .Select(x => $"[{x.Ref}] is a source of {string.Join(" and ", x.Themes)}, so it cannot confirm {(x.Themes.Count == 1 ? "that theme" : "those themes")}; set it only against themes it does not feed")
            .ToList();
        string circular = feeds.Count == 0 ? "" : $" {string.Join("; ", feeds)}.";
        return $" Some of the studies are themselves reviews of other studies, earlier reviews: {list}. Say in one or two sentences how this review's findings agree or disagree with them, from what the results above report of them, and name each as an earlier review (for example \"an earlier systematic review [n] reached the same view\"); never cite one as primary evidence for a finding of this review.{circular} Keep to the rule on references per sentence.";
    }
}
