using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Thematic synthesis stage. In order: the coding of the included studies from their verified findings, the codebook
// that groups the codes into themes, a second, independent coding (reported, it does not change the themes; it runs
// while the subsections are written, is awaited after them and records its own failure instead of throwing), one cited
// subsection per theme from that theme's studies only, each with its coverage fill pass so every study of a theme is
// cited (written in parallel, assembled in theme order), the answers to the research questions and then the discussion
// that builds on them (issue #446), and the peer review per section with the same coverage guard. The writing stages
// are shared by every kind of review (ReviewWriter), and so is the citation repair of cited sentences the support check
// rejects (Verification/CitationRepairer.cs).
//
// A study whose text shows no result where the inclusion criteria ask for an evaluation (EvaluationCheck, #1173) is not
// coded: it joins the studies left out of every theme, with its reason, so no section cites it for a finding.
//
// The research questions go to every step from the coding on (issues #124 and #430); without them the prompts are as
// before, and the codebook also gets the eligibility criteria as the reviewer typed them. Coding and codebook answers
// are reused from an identical earlier prompt to the same model, so a rerun on the same studies gets the same themes;
// the counts go to thematic-codebook.json and the methods text. A result without sections means the synthesis falls
// back to the single-pass writer, with the reason in ThematicCodebook.FallbackReason. Every step is recorded
// (thematic-codebook.json, peer-review-feedback.json, citation-audit.json), and every model answer is checked in code
// before it is used. The settings are the "Synthesis" section (thematic synthesis, dual coding and citation repair).
// The result also keeps the answers (null without questions or when they failed) and the evidence the sections were
// written from, for the closing sections written after them.
//
// A rapid run (decision 0021) is a short brief: its codebook has at most RapidProfile.MaxThemes themes, and it writes no
// discussion and no answers to the research questions; the peer review still reads every theme subsection.
public partial class PrismaReviewEngine
{
    public SynthesisOptions Synthesis { get; init; } = new();

    private sealed class ThematicResult
    {
        public ThematicCodebook Codebook { get; init; } = new();
        public List<SynthesisSection> Sections { get; } = new();
        public string Discussion { get; set; } = "";

        public IReadOnlyList<string>? Answers { get; set; }
        public PeerReviewLog? PeerReview { get; set; }

        public ReviewEvidence? Evidence { get; set; }
    }

    private async Task<ThematicResult> RunThematicSynthesisAsync(Guid runId,
        IChatCompletionService chat, string query, string objective, ReviewState state,
        IReadOnlyList<ReferencedPaper> papers, int referenceCount)
    {
        var book = new ThematicCodebook();
        var result = new ThematicResult { Codebook = book };
        var extractions = state.Extractions ?? new List<StudyExtraction>();
        string goal = string.IsNullOrWhiteSpace(objective) ? query : objective;
        var questions = state.ResearchQuestions ?? new List<string>();
        bool rapid = RapidProfile.IsRapid(state.Method);
        if (Cache.Enabled) book.Reuse = new SynthesisReuse();

        var heldBack = EvaluationCheck.HeldBack(papers, extractions, state.InclusionCriteria);
        var toCode = papers.Where(p => heldBack.All(h => h.Reference != p.ReferenceNumber)).ToList();
        List<ThematicCode> codes;
        using (LlmStage.Begin("thematic-coding"))
        {
            ReportProgress(runId, state, RunProgress.Synthesis, RunProgress.Phase(RunProgress.SynthesisPhases, 1, 0), $"Coding {toCode.Count} studies");
            var (c, uncoded) = await ThematicSynthesis.CodeStudiesAsync(chat, goal, toCode, extractions,
                Synthesis.CodingBatchSize, Llm.QualityParallelism,
                (done, total) => ReportProgress(runId, state, RunProgress.Synthesis, RunProgress.Phase(RunProgress.SynthesisPhases, 1, (double)done / total), $"Coding studies: {Of(done, total, "batches")}"),
                questions, CriteriaForCodebook(state), new SynthesisCache(Cache, Llm.ModelFor("thematic-coding")), book.Reuse);
            codes = c;
            book.Codes = codes;
            book.Uncoded.AddRange(heldBack.Concat(uncoded).OrderBy(u => u.Reference));
        }
        if (codes.Count == 0)
        {
            book.FallbackReason = "no study could be coded";
            return result;
        }

        try
        {
            ReportProgress(runId, state, RunProgress.Synthesis, RunProgress.Phase(RunProgress.SynthesisPhases, 2, 0), $"Grouping {codes.Count} codes into themes");
            using (LlmStage.Begin("thematic-codebook"))
            {
                var unanswered = questions.Count == 0 ? null : new List<UnansweredQuestion>();
                var (themes, unplaced) = await ThematicSynthesis.BuildCodebookAsync(chat, goal, codes, rapid ? RapidProfile.ThemeCap(Synthesis.MaxThemes) : Math.Max(2, Synthesis.MaxThemes), CriteriaForCodebook(state), questions, unanswered,
                    new SynthesisCache(Cache, Llm.ModelFor("thematic-codebook")), book.Reuse);
                book.Unanswered = unanswered;
                book.Themes = themes;
                book.Uncoded.AddRange(unplaced);
                book.Uncoded = book.Uncoded.OrderBy(u => u.Reference).ToList();
            }
        }
        catch (Exception ex)
        {
            book.FallbackReason = $"the codebook could not be built ({LogText.Sanitize(ex.Message)})";
            _log.LogWarning("Thematic codebook failed, falling back to the single-pass synthesis: {Message}", LogText.Sanitize(ex.Message));
            return result;
        }
        if (book.Themes.Count == 0)
        {
            book.FallbackReason = "the codebook had no themes";
            return result;
        }

        Task<SecondCoding>? secondCoding = null;
        if (Synthesis.DualCoding)
        {
            using (LlmStage.Begin("thematic-coding-second"))
                secondCoding = ThematicSynthesis.SecondCodingAsync(chat, book.Themes, codes);
        }

        var evidence = SystematicEvidence.Build(book, state.SynthesizedRecords, papers, extractions, questions);
        result.Evidence = evidence;
        var profile = WritingProfile.Systematic;
        void Warn(string message) => _log.LogWarning("{Message}", LogText.Sanitize(message));
        ReportProgress(runId, state, RunProgress.Synthesis, RunProgress.Phase(RunProgress.SynthesisPhases, 3, 0), $"Writing {book.Themes.Count} theme subsections");
        var (sections, coverage) = await ReviewWriter.WriteThemesAsync(chat, profile, goal, evidence, referenceCount, Llm.QualityParallelism,
            (n, total) => ReportProgress(runId, state, RunProgress.Synthesis, RunProgress.Phase(RunProgress.SynthesisPhases, 3, (double)n / total), $"Theme subsections: {Of(n, total, "written")}"),
            Warn);
        if (secondCoding != null) book.SecondCoding = await secondCoding;
        book.Coverage.AddRange(coverage);
        result.Sections.AddRange(sections);
        if (result.Sections.Count == 0)
        {
            book.FallbackReason = "no theme subsection could be written";
            return result;
        }

        if (!rapid)
        {
            ReportProgress(runId, state, RunProgress.Synthesis, RunProgress.Phase(RunProgress.SynthesisPhases, 4, 0), "Writing the discussion");
            using (LlmStage.Begin("discussion"))
            {
                var written = await ReviewWriter.WriteDiscussionAndAnswersAsync(chat, profile, query, goal, result.Sections, evidence, referenceCount, message =>
                {
                    Warn(message);
                    (book.WritingNotes ??= new()).Add(message);
                }, questions, book.Unanswered?.Select(u => u.Question).ToList());
                (result.Discussion, result.Answers) = (written.Text, written.Answers);
            }
        }

        ReportProgress(runId, state, RunProgress.Synthesis, RunProgress.Phase(RunProgress.SynthesisPhases, 5, 0), "Automated peer review");
        using (LlmStage.Begin("automated-peer-review"))
            (result.PeerReview, result.Discussion) = await ReviewWriter.PeerReviewAsync(chat, profile, result.Sections, result.Discussion, evidence, referenceCount, Llm.QualityParallelism, Warn, goal, questions, result.Answers);

        return result;
    }

    public static string RemoveReference(string sentence, int reference) => CitationRepairer.RemoveReference(sentence, reference);

    public static bool NeedsRepair(CitationSupportResult r) => CitationRepairer.NeedsRepair(r);

    private static string CriteriaForCodebook(ReviewState state) => string.Join("\n", new[]
    {
        string.IsNullOrWhiteSpace(state.InclusionCriteria) ? null : $"Include: {state.InclusionCriteria.Trim()}",
        string.IsNullOrWhiteSpace(state.ExclusionCriteria) ? null : $"Exclude: {state.ExclusionCriteria.Trim()}",
    }.Where(line => line != null));
}
