using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The front matter, artifact and closing sections of a systematic report, and the facts about the run they may use.
// PRISMA items 5 to 8 describe what the run did, so they are written in code from its configuration and ledger, not by
// the model (see MethodsSectionWriter). The title, abstract, rationale and objectives are written by the step every
// kind of review shares (Synthesis/ReviewWriter/ReviewWriter.cs), after the closing sections, and get the answers and the conclusion
// as checked text, so the abstract states the review's reading as they do (#446). The abstract may only use numbers
// counted in code or stated in the results, and the rationale's citations are checked later like every other sentence;
// the first draft is written only when that step fails. The artifact and the closing sections (limitations of the
// evidence, implications, future research and the conclusion, PRISMA 23b and 23d) read the same finished sections and
// neither reads the other, so they run beside each other, and a failure of any is thrown after all have finished. The
// front matter's three language edits are sent together; objectives written in code from the research questions are not
// edited. Figures sent back or kept are on file in thematic-codebook.json (#452).
//
// The facts the front matter gets are counted in code: whether the included set holds preprints, so the abstract cannot
// call them "peer-reviewed studies"; each study's design and what it was read from (#146); the counts, with zero in
// words so the abstract does not report "removed 0 duplicates" (#676); and the certainty of each answer as the paper's
// certainty table rates it (SystematicCertainty), so the abstract and conclusion claim no more than it allows (#676).
// An abstract that gives both the records identified and screened must give every removal between them too, as the flow
// diagram counts them (#118), and one that speaks of the themes or the number of included studies must say how many are
// in no theme (#447). The excluded count holds the records the peer-reviewed-only filter took out, as the methods
// text counts them, so screened equals included plus excluded in the facts too (#1105). The abstract is written to
// PRISMA 2020 for Abstracts (#1030): code writes its objectives,
// methods, counts, funding and registration (AbstractFrame) from the same ledger values as the methods section, the
// model the rest. The language edit sees only the model's four parts and is kept only when it gives back the same
// headings; when the front matter fails, the draft's one-paragraph abstract is used and edited as before. The title is
// kept a title: its first line, no closing full stop, and a neutral title from the query when the model returned a
// paragraph or nothing.
public partial class PrismaReviewEngine
{
    private static string IncludedFacts(ReviewState finalState)
    {
        var venueBreakdown = finalState.SynthesizedRecords
            .GroupBy(r => r.VenueType)
            .Select(g => MethodsSectionWriter.VenueNoun(g.Key, g.Count()))
            .ToList();
        return $"{finalState.SynthesizedRecords.Count} included record(s)" +
            (venueBreakdown.Count > 0 ? $" ({string.Join(", ", venueBreakdown)})" : "") +
            $"; the peer-reviewed-only filter was {(finalState.PeerReviewOnlyToggle ? "ON" : "OFF")}.";
    }

    private static string ScreeningFacts(ReviewState finalState) => finalState.Stats.HumanReviewed > 0
        ? $"a language model screened the records and a human reviewer then checked {finalState.Stats.HumanReviewed} decisions and changed {(finalState.Stats.HumanOverrides == 0 ? "none" : finalState.Stats.HumanOverrides)}. Do not claim any other human involvement."
        : "done by a language model only; do not claim that any human screened, verified or reviewed records during the run.";

    private sealed record SystematicMethods(string Eligibility, string Sources, string Search, string Selection, string Inclusion = "", string Exclusion = "");

    private SystematicMethods MethodsFromLedger(ReviewState finalState, string query, string inc, string exc, List<string> effectivePerspectives,
        string temperature = MethodsSectionWriter.ZeroTemperature)
    {
        var selectedNames = finalState.SelectedSources.Select(SourceCatalog.DisplayNameFor).ToList();
        var unavailableNames = finalState.UnavailableSources.Select(SourceCatalog.DisplayNameFor).ToList();
        string methodsEligibility = (finalState.Frame is { } frame ? frame.MethodsSentence() + " " : "") + MethodsSectionWriter.Eligibility(inc, exc, finalState.PeerReviewOnlyToggle);
        string methodsSources = MethodsSectionWriter.InformationSources(selectedNames, unavailableNames, finalState.SearchLogs, finalState.Timestamp,
            finalState.Stats.IdentifiedViaCitations, finalState.CitationChainingRequested, finalState.SeedChaining,
            finalState.ArxivCategories);
        string methodsSearch = MethodsSectionWriter.SearchStrategy(query, effectivePerspectives, finalState.MaxResultsPerSource,
            finalState.Stats.DuplicatesRemoved, finalState.Stats.CappedBeyondMaxResults, finalState.YearFrom, finalState.YearTo, finalState.Stats.OutsideDateRange,
            finalState.SearchStringsReviewed, finalState.SearchStringYields);
        if (RapidProfile.IsRapid(finalState.Method)) methodsSearch = $"{methodsSearch.TrimEnd()} {RapidLimitsText.Method(finalState).TrimEnd()}";
        string methodsSelection = MethodsSectionWriter.SelectionProcess(finalState.PeerReviewOnlyToggle, finalState.Stats, finalState.HumanScreeningReviewRequested, finalState.HumanScreeningReviewOutcome, Llm.DisplayNameFor("screening"),
            Llm.DisplayNameFor(LlmOptions.SecondScreeningStage), temperature: temperature, targeted: finalState.TargetedScreening);
        if (ExclusionReasons.Sentence(finalState.Phases.Screening) is { } exclusionSentence)
            methodsSelection += " " + exclusionSentence;
        if (RetractionCheckText.Sentence(finalState.RetractionCheck) is { Length: > 0 } retractionSentence)
            methodsSelection += " " + retractionSentence;
        if (BlindSampleText.Methods(finalState.BlindSample) is { } blindSentence)
            methodsSelection += " " + blindSentence;
        (methodsSearch, methodsSelection) = LivingMethodText.ForUpdate(finalState, methodsSearch, methodsSelection);
        return new SystematicMethods(methodsEligibility, methodsSources, methodsSearch, methodsSelection, inc, exc);
    }

    private async Task WriteFrontArtifactAndClosingAsync(ReportRun run)
    {
        var chat = run.Chat;
        var finalState = run.State;
        var thematic = run.Thematic;
        bool useThematic = run.UseThematic;
        var sections = run.Sections;
        string query = run.Query, explicitObjective = run.Objective, referenceListMapping = run.ReferenceList;
        string includedFacts = run.IncludedFacts, screeningFacts = run.ScreeningFacts;
        string synthesisProse = run.SynthesisProse, discussionText = run.DiscussionText;
        int referenceCount = run.ReferenceCount;

        ReportProgress(run.SessionId, finalState, RunProgress.Synthesis, RunProgress.Phase(RunProgress.SynthesisPhases, 5, 1), "Title, abstract and introduction");
        var frame = AbstractFrameFor(run);
        var resultSections = sections.Count > 0 ? (IReadOnlyList<SynthesisSection>)sections
            : new[] { new SynthesisSection { Field = "synthesisResultsItem", Heading = "Results", Text = synthesisProse } };
        async Task<(FrontMatter? Front, ReportDraft? Draft, (string Text, StyleDeltaLog Delta) Abstract, (string Text, StyleDeltaLog Delta) Rationale, (string Text, StyleDeltaLog Delta) Objectives)> FrontAndStyleAsync(Task<ClosingSections?> closingTask)
        {
            var closing = await closingTask;
            var written = await ReviewWriter.WriteFrontMatterAsync(chat, WritingProfile.Systematic, query, explicitObjective,
                FrontMatterFacts(finalState, useThematic ? thematic!.Codebook : null, includedFacts, screeningFacts) + EvidenceBaseFacts(useThematic ? thematic!.Evidence : null),
                resultSections, discussionText, referenceListMapping + BackgroundReferences.PromptBlock(run.Background, run.BackgroundPapers), referenceCount + run.Background.Count, message =>
                {
                    _log.LogWarning("{Message}", LogText.Sanitize(message));
                    if (thematic != null) lock (thematic.Codebook) (thematic.Codebook.WritingNotes ??= new()).Add(message);
                },
                abstractRule: text => AbstractCountsProblem(text, finalState.Stats) ?? AbstractUnplacedProblem(text, finalState.Stats.Included, useThematic ? thematic!.Codebook.Uncoded.Count : 0),
                questions: finalState.ResearchQuestions,
                answers: AnswersFor(finalState, thematic, closing).Answers, conclusion: closing?.Conclusion,
                weakSources: SystematicEvidence.WeakSources(finalState.Extractions ?? new List<StudyExtraction>()),
                certainty: CertaintyOf(finalState, thematic, AnswersFor(finalState, thematic, closing).Answers), frame: frame);
            var draft = written == null ? (await run.Fallback.Value).Draft : null;
            using (LlmStage.Begin("style"))
            {
                var abstractTask = StyleAbstractAsync(chat, written, draft, frame);
                var rationaleTask = LanguageEditor.RefineAcademicProseAsync(chat, "Rationale", written?.Rationale ?? draft!.Rationale);
                var objectivesTask = ReviewWriter.ObjectivesFromQuestions(finalState.ResearchQuestions, null, namesQuestions: false, objective: explicitObjective) is { } codeObjectives
                    ? Task.FromResult((codeObjectives, new StyleDeltaLog("Objectives", codeObjectives, codeObjectives, Applied: false, Note: "Written in code from the research questions in the protocol; not sent through the language edit.")))
                    : LanguageEditor.RefineAcademicProseAsync(chat, "Objectives", written?.Objectives ?? draft!.Objectives);
                await Task.WhenAll(abstractTask, rationaleTask, objectivesTask);
                return (written, draft, await abstractTask, await rationaleTask, await objectivesTask);
            }
        }

        string artifactKind = ArtifactKinds.Normalize(finalState.ArtifactKind);
        async Task<ReviewArtifact?> ArtifactAsync()
        {
            if (artifactKind == ArtifactKinds.None) return null;
            ReportProgress(run.SessionId, finalState, RunProgress.Synthesis, RunProgress.Phase(RunProgress.SynthesisPhases, 6, 0), "Building the artifact");
            string results = sections.Count > 0
                ? string.Join("\n\n", sections.Select(x => $"THEME: {x.Heading}\n{x.Text}")) + $"\n\nDISCUSSION:\n{discussionText}"
                : $"{synthesisProse}\n\nDISCUSSION:\n{discussionText}";
            using (LlmStage.Begin("artifact"))
                return await ArtifactBuilder.BuildAsync(chat, artifactKind, finalState.SynthesisTargetDirective ?? "",
                    explicitObjective, results, referenceListMapping, referenceCount,
                    ReviewWriter.FigureKeys(string.Join("\n", (thematic?.Answers ?? Array.Empty<string>()).Append(discussionText)), includedFacts + "\n" + screeningFacts));
        }

        async Task<ClosingSections?> ClosingAsync() => useThematic && thematic!.Evidence != null && !RapidProfile.IsRapid(finalState.Method)
            ? await ReviewWriter.WriteClosingAsync(chat, WritingProfile.Systematic, query, explicitObjective,
                FrontMatterFacts(finalState, thematic.Codebook, includedFacts, screeningFacts), resultSections, discussionText,
                thematic.Evidence, referenceCount, message =>
                {
                    _log.LogWarning("{Message}", LogText.Sanitize(message));
                    lock (thematic.Codebook) (thematic.Codebook.WritingNotes ??= new()).Add(message);
                },
                finalState.ResearchQuestions, thematic.Codebook.Unanswered?.Select(u => u.Question).ToList(), thematic.Answers,
                CertaintyOf(finalState, thematic, thematic.Answers))
            : null;

        var artifactTask = ArtifactAsync();
        var closingTask = ClosingAsync();
        var frontTask = FrontAndStyleAsync(closingTask);
        await Task.WhenAll(frontTask, artifactTask, closingTask);
        run.Closing = await closingTask;
        (run.Answers, run.AnswersFromEvidence) = AnswersFor(finalState, thematic, run.Closing);
        NoteMissingClosing(run);
        var (front, draft, styledAbstract, styledRationale, styledObjectives) = await frontTask;
        run.Artifact = await artifactTask;

        string frontNote = front == null ? "The front-matter step failed; the first draft's text was used." : "";
        string titleText = front?.Title ?? draft!.Title;
        run.Title = CleanTitle(titleText, query);
        run.Deltas.Add(new StyleDeltaLog("Title", titleText, run.Title, Applied: false, Note: "Title is not sent through the language edit." + (frontNote.Length > 0 ? " " + frontNote : "")));
        run.Deltas.Add(styledAbstract.Delta);
        run.Deltas.Add(styledRationale.Delta);
        run.Deltas.Add(styledObjectives.Delta);
        run.Abstract = styledAbstract.Text;
        run.Rationale = styledRationale.Text;
        run.Objectives = styledObjectives.Text;
        if (string.IsNullOrWhiteSpace(run.Abstract)) run.Abstract = front?.Abstract ?? draft!.Abstract;
        if (string.IsNullOrWhiteSpace(run.Rationale)) run.Rationale = front?.Rationale ?? draft!.Rationale;
        if (string.IsNullOrWhiteSpace(run.Objectives)) run.Objectives = front?.Objectives ?? draft!.Objectives;
        run.Rationale = ReviewWriter.CitedSentencesOnly(run.Rationale, out var uncited);
        if (uncited != null) run.Deltas.Add(uncited);
    }

    private AbstractFrame AbstractFrameFor(ReportRun run)
    {
        var state = run.State;
        var sources = state.SearchLogs.Count == 0 ? new List<string>()
            : state.SelectedSources.Select(SourceCatalog.DisplayNameFor).Except(state.UnavailableSources.Select(SourceCatalog.DisplayNameFor)).ToList();
        int unplaced = run.UseThematic ? run.Thematic!.Codebook.Uncoded.Count : 0;
        return AbstractFrame.For(state, run.Query, run.Objective, run.Methods.Inclusion, run.Methods.Exclusion, sources, run.UseThematic, unplaced,
            PaperDeclarations.Funding(_supportStatement));
    }

    private static async Task<(string Text, StyleDeltaLog Delta)> StyleAbstractAsync(IChatCompletionService chat, FrontMatter? written, ReportDraft? draft, AbstractFrame frame)
    {
        if (written?.ModelAbstract is not { Length: > 0 } model)
            return await LanguageEditor.RefineAcademicProseAsync(chat, "Abstract", written?.Abstract ?? draft!.Abstract);
        var (refined, delta) = await LanguageEditor.RefineAcademicProseAsync(chat, "Abstract", model);
        string[] Headings(string text) => AbstractParts.Split(text).Select(p => p.Heading ?? "").ToArray();
        if (Headings(refined).SequenceEqual(Headings(model))) return (frame.Assemble(refined), delta);
        return (frame.Assemble(model), delta with
        {
            Applied = false,
            Note = (delta.Note + " The edit did not keep the abstract's four headings, so the text before the edit was kept.").Trim(),
        });
    }

    private static IReadOnlyList<AnswerCertainty>? CertaintyOf(ReviewState state, ThematicResult? thematic, IReadOnlyList<string>? answers)
    {
        var questions = state.ResearchQuestions;
        if (questions is not { Count: > 0 } || answers?.Count != questions.Count) return null;
        var report = new PrismaReport { ResearchAnswers = questions.Select((q, i) => new ResearchAnswer { Number = i + 1, Question = q, Answer = answers[i] }).ToList() };
        return SystematicCertainty.Assess(report, thematic?.Codebook, state.Extractions)?.Answers
            .Select(a => new AnswerCertainty(ReviewWriter.QuestionId(a.Number - 1), a.Overall)).ToList();
    }

    private static string FrontMatterFacts(ReviewState state, ThematicCodebook? book, string includedFacts, string screeningFacts)
    {
        var s = state.Stats;
        var lines = new List<string>
        {
            RecordCountsFact(state),
            $"Included set: {includedFacts}",
            $"Screening: {screeningFacts}",
            ReadingBasisText.FrontMatterFact(state),
        };
        if (SearchAdequacy.AbstractFact(state) is { Length: > 0 } pilot) lines.Add(pilot);
        if (book != null) lines.Add($"Thematic synthesis: {book.Themes.Count} theme{(book.Themes.Count == 1 ? "" : "s")} from {book.Codes.Count} code{(book.Codes.Count == 1 ? "" : "s")}.");
        if (book is { Uncoded.Count: > 0 }) lines.Add(UnplacedFact(book.Uncoded.Count));
        if (RemovalsBeforeScreening(s).Any(r => r.Label != "duplicates"))
            lines.Add("Wherever both the records identified and the records screened are given, every removal between them is given too, as listed above.");
        return string.Join("\n", lines);
    }

    public static string RecordCountsFact(ReviewState state)
    {
        var s = state.Stats;
        int excluded = s.Excluded;
        return $"Records identified: {s.TotalIdentified}; {(s.DuplicatesRemoved > 0 ? $"duplicates removed: {s.DuplicatesRemoved}" : "no duplicates were found")}{OtherRemovals(state)}; " +
               $"records screened: {PrismaFlowCounts.ScreenedByModel(s)}; included: {s.Included}; excluded: {(excluded > 0 ? $"{excluded}" : "none")}.";
    }

    private static string EvidenceBaseFacts(ReviewEvidence? evidence) =>
        string.IsNullOrWhiteSpace(evidence?.BaseFacts) ? ""
            : $"\nEvidence base (from the data extraction; name the design of a cited study only as given here): {evidence.BaseFacts}";

    private static string OtherRemovals(ReviewState state)
    {
        var s = state.Stats;
        string range = state.YearFrom > 0 && state.YearTo > 0 ? $" ({state.YearFrom} to {state.YearTo})" : "";
        var parts = new List<string>();
        if (s.OutsideDateRange > 0) parts.Add($"removed because their publication year was outside the year range{range}: {s.OutsideDateRange}");
        if (s.OtherLanguage > 0) parts.Add($"removed because their source names a language other than English: {s.OtherLanguage}");
        if (s.CappedBeyondMaxResults > 0) parts.Add($"removed over the per-source cap: {s.CappedBeyondMaxResults}");
        if (s.FailedPeerReviewCheck > 0) parts.Add($"removed before screening by the peer-reviewed-only filter: {s.FailedPeerReviewCheck}");
        if (s.ScreeningErrors > 0) parts.Add($"could not be screened: {s.ScreeningErrors}");
        return string.Concat(parts.Select(p => "; " + p));
    }

    private static List<(string Label, int Count)> RemovalsBeforeScreening(ReviewStats s) =>
        new List<(string Label, int Count)>
        {
            ("duplicates", s.DuplicatesRemoved),
            ("the records outside the year range", s.OutsideDateRange),
            ("the records not in English", s.OtherLanguage),
            ("the records over the per-source cap", s.CappedBeyondMaxResults),
            ("the records that were not peer reviewed", s.FailedPeerReviewCheck),
            ("the records that could not be screened", s.ScreeningErrors),
        }.Where(r => r.Count > 0).ToList();

    public static string? AbstractCountsProblem(string abstractText, ReviewStats s)
    {
        if (s.TotalIdentified == PrismaFlowCounts.ScreenedByModel(s)) return null;
        var numbers = ReviewWriter.NumbersIn(abstractText);
        if (!numbers.Contains(s.TotalIdentified.ToString()) || !numbers.Contains(PrismaFlowCounts.ScreenedByModel(s).ToString())) return null;
        var missing = RemovalsBeforeScreening(s).Where(r => !numbers.Contains(r.Count.ToString())).ToList();
        return missing.Count == 0 ? null
            : $"the abstract gives the {s.TotalIdentified} records identified and the {PrismaFlowCounts.ScreenedByModel(s)} screened but leaves out " +
              $"{string.Join(" and ", missing.Select(r => $"{r.Label} ({r.Count})"))}; give every removal between them, as the facts list them.";
    }

    public static string UnplacedFact(int unplaced) =>
        $"Studies placed in no theme: {unplaced} (the themes rest on the others; an abstract that describes the themes or gives the included studies says so).";

    private static readonly Regex ThemeWord = new(@"\bthem(?:e|es|atic)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? AbstractUnplacedProblem(string abstractText, int included, int unplaced)
    {
        if (unplaced <= 0 || string.IsNullOrWhiteSpace(abstractText)) return null;
        var numbers = ReviewWriter.CountsIn(abstractText);
        if (!ThemeWord.IsMatch(abstractText) && !numbers.Contains(included.ToString())) return null;
        return numbers.Contains(unplaced.ToString()) ? null
            : $"the abstract describes the themes or the {included} included studies but not the {unplaced} placed in no theme; say how many studies the themes leave out, as the facts give it.";
    }

    public static string CleanTitle(string rawTitle, string query)
    {
        string t = (rawTitle ?? "").Split('\n')[0].Trim().TrimEnd('.');
        int words = t.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        bool looksLikeParagraph = Regex.Matches(t, @"[.!?]\s+[A-Z]").Count > 0 || words > 30;
        if (string.IsNullOrWhiteSpace(t) || t == "Extraction failed" || looksLikeParagraph)
            return $"{query.Trim()}: A Systematic Literature Review";
        return t;
    }
}
