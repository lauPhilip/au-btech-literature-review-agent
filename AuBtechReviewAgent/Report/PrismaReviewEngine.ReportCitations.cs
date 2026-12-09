using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The citation check of a systematic report, its coverage of the included studies, and the files the report is written
// to. Every cited text (the synthesis overview, the theme subsections, the discussion, the cited elements of the
// artifact, the closing sections, and one field per answer, so each is checked and repaired on its own and kept when
// the closing step fails, #561) is first turned from any Markdown back into plain prose, so the checked sentences are
// exactly those shown on the page and in main.tex; each change is listed under FormattingChanges in
// citation-audit.json. The limitations of the review processes are written in code and cite nothing, so they are not
// checked.
//
// Every [n] marker must resolve to an entry in the run's reference list (a STORM-style guardrail): an invented or
// miscounted number is stripped by CitationValidator and the removal is logged on disk. The support check then asks
// whether the cited paper says what the sentence claims, with the verified extraction quotes as evidence too. Sentences
// whose citation was rejected are rewritten from the cited paper's evidence or lose the citation, and checked again; a
// second pass removes what is still not supported (#135). The check and repair are shared by every kind of review
// (Verification/Grounding.cs), and the counts go to the run's stats. A theme subsection that cites a study not coded
// under its theme is flagged, not removed, in a sentence singular or plural by the count (#119).
//
// The coverage sentence counts only the results and the discussion, so a study cited only in the rationale or the
// closing sections is not synthesised (#447). The checked texts are put back, diagram blocks are re-appended only when
// they pass the check in code, written to diagram-check.json (#538), and citation-audit.json, the style ledger and
// prisma-report.json are written. The methods paragraph gives the steps in the order they ran with counts that add up
// (#679); items 9 to 11 come from the extraction and appraisal the run produced, with the reference completion as part
// of data collection; a pilot search is not called a systematic review in its title (#554); and the conclusion answers
// the questions (#968).
// The rationale may also cite the earlier reviews, numbered after the included studies and checked against their
// abstracts; only the ones it still cites after the check stay in the list (BackgroundReferences, #1025).
public partial class PrismaReviewEngine
{
    public static string OutsideThemeSentence(int count) => count switch
    {
        0 => "In the theme subsections, no citation refers to a study not coded under that theme.",
        1 => "In the theme subsections, 1 citation refers to a study not coded under that theme and is flagged in the audit.",
        _ => $"In the theme subsections, {count} citations refer to a study not coded under that theme and are flagged in the audit.",
    };

    private sealed record CitationCheck(List<(string Field, string Text)> Fields, List<StrippedCitation> Strips, List<CitationSupportResult> Checks,
        CitationSupportSummary Initial, CitationSupportSummary Summary, List<CitationRepair> Repairs, List<RemovedCitation> Removed,
        List<RepairSenseCheck> Sense, CitationCheckSteps? Steps);

    private sealed record CoverageResult(Dictionary<string, string> TextOf, SortedSet<int> Cited, List<UncodedStudy> NotCited, string Sentence);

    private async Task<CitationCheck> CheckCitationsAsync(ReportRun run)
    {
        var sessionId = run.SessionId;
        var chat = run.Chat;
        var finalState = run.State;
        var thematic = run.Thematic;
        var sections = run.Sections;
        var closing = run.Closing;
        var artifact = run.Artifact;
        var papersForCheck = run.Papers;
        int referenceCount = run.ReferenceCount;
        string cleanRationale = run.Rationale, synthesisProse = run.SynthesisProse, discussionText = run.DiscussionText;
        string Plain(string text, string field) => run.Plain(text, field);

        var fields = new List<(string Field, string Text)> { ("rationaleItem", Plain(cleanRationale, "rationaleItem")), ("synthesisResultsItem", Plain(synthesisProse, "synthesisResultsItem")) };
        fields.AddRange(sections.Select(s => (s.Field, Plain(s.Text, s.Field))));
        fields.Add(("discussionItem", Plain(discussionText, "discussionItem")));
        if (closing != null)
        {
            fields.Add(("evidenceLimitationsItem", Plain(closing.EvidenceLimitations, "evidenceLimitationsItem")));
            fields.Add(("implicationsItem", Plain(closing.Implications, "implicationsItem")));
            fields.Add(("futureResearchItem", Plain(closing.FutureResearch, "futureResearchItem")));
            fields.Add(("conclusionItem", Plain(closing.Conclusion, "conclusionItem")));
        }
        for (int i = 0; i < (run.Answers?.Count ?? 0); i++)
            fields.Add(($"researchAnswer{i + 1}", Plain(run.Answers![i], $"researchAnswer{i + 1}")));
        if (artifact is { Error: null }) fields.AddRange(artifact.CitableTexts().ToList());

        var citationStrips = new List<StrippedCitation>();
        for (int i = 0; i < fields.Count; i++)
        {
            var validation = CitationValidator.ValidateAndStrip(fields[i].Text, BackgroundReferences.CitableIn(fields[i].Field, referenceCount, run.Background.Count), fields[i].Field);
            fields[i] = (fields[i].Field, validation.CleanedText);
            citationStrips.AddRange(validation.Stripped);
        }
        finalState.Stats.InvalidCitationsStripped += citationStrips.Count;

        var verifiedFindings = (finalState.Extractions ?? new List<StudyExtraction>())
            .ToDictionary(e => e.ReferenceNumber, e => (IReadOnlyList<string>)ThematicSynthesis.VerifiedFindings(e).Select(f => f.Finding.Quote).ToList());
        var grounding = await Grounding.CheckAndRepairAsync(chat, fields, papersForCheck.Concat(run.BackgroundPapers).ToList(), verifiedFindings, referenceCount + run.Background.Count,
            new GroundingOptions(Llm.ParallelismFor("citation-check"), Synthesis.SecondCitationCheck, Synthesis.RepairCitations),
            checking: count => ReportProgress(sessionId, finalState, RunProgress.Checking, 0, $"Checking {count} citations"),
            checkProgress: (second, done, total) => ReportProgress(sessionId, finalState, RunProgress.Checking,
                RunProgress.Phase(RunProgress.CheckingPhases, second ? 1 : 0, (double)done / total),
                second ? $"Second check: {Of(done, total, "papers")}" : $"First check: {Of(done, total, "papers")}"),
            repairing: count => ReportProgress(sessionId, finalState, RunProgress.Checking, RunProgress.Phase(RunProgress.CheckingPhases, 2, 0),
                $"Repairing {count} citations and checking them again"));
        fields = grounding.Fields;
        var supportChecks = grounding.Checks;
        finalState.BackgroundReferences = run.Background.Count == 0 ? null : BackgroundReferences.KeepCited(fields, run.Background, referenceCount, supportChecks);
        var initialSummary = grounding.Steps?.FirstSummary(grounding.BeforeRepair) ?? grounding.BeforeRepair;
        var repairs = grounding.Repairs;
        finalState.Stats.CitationsRepaired = repairs.Count(r => r.Pass == 1 && r.Action is ("rewrite" or "drop_citation" or "delete"));

        var themeOfField = sections.ToDictionary(s => s.Field, s => thematic?.Codebook.Themes.FirstOrDefault(t => t.Id == s.ThemeId));
        foreach (var check in supportChecks)
        {
            if (themeOfField.TryGetValue(check.Field, out var theme) && theme != null && !theme.Studies.Contains(check.Reference))
                check.ThemeNote = $"Study [{check.Reference}] was not coded under the theme \"{theme.Name}\".";
        }
        finalState.Stats.CitationsOutsideTheme = supportChecks.Count(c => c.ThemeNote != null);

        var supportSummary = CitationSupportSummary.From(supportChecks, grounding.Removed.Count);
        finalState.Stats.CitationsRemoved = supportSummary.Removed;
        finalState.Stats.CitationsChecked = supportSummary.Checked;
        finalState.Stats.CitationsSupported = supportSummary.Supported;
        finalState.Stats.CitationsPartiallySupported = supportSummary.PartiallySupported;
        finalState.Stats.CitationsNotSupported = supportSummary.NotSupported;
        finalState.Stats.CitationsUnverifiable = supportSummary.Unverifiable;
        finalState.Stats.CitationsInsufficientEvidence = supportSummary.InsufficientEvidence;
        finalState.Stats.CitationsSecondChecked = supportSummary.SecondChecked;
        finalState.Stats.CitationsUpgradedBySecondCheck = supportSummary.UpgradedBySecondCheck;
        return new CitationCheck(fields, citationStrips, supportChecks, initialSummary, supportSummary, repairs, grounding.Removed, grounding.Sense ?? new(), grounding.Steps);
    }

    private async Task<CoverageResult> RecordCoverageAsync(ReportRun run, List<(string Field, string Text)> fields)
    {
        var sessionId = run.SessionId;
        var finalState = run.State;
        var thematic = run.Thematic;
        bool useThematic = run.UseThematic;
        int referenceCount = run.ReferenceCount;

        var textOf = fields.ToDictionary(f => f.Field, f => f.Text);
        var resultFields = run.Sections.Select(x => x.Field).Append("synthesisResultsItem").Append("discussionItem").ToHashSet(StringComparer.Ordinal);
        var citedStudies = new SortedSet<int>(fields.Where(f => resultFields.Contains(f.Field)).SelectMany(f => ThematicSynthesis.CitedIn(f.Text)).Where(r => r >= 1 && r <= referenceCount));
        var notCited = new List<UncodedStudy>();
        for (int refNo = 1; refNo <= referenceCount; refNo++)
        {
            if (citedStudies.Contains(refNo)) continue;
            var uncodedReason = thematic?.Codebook.Uncoded.FirstOrDefault(u => u.Reference == refNo)?.ReasonInSentence();
            var theme = useThematic ? thematic!.Codebook.Themes.FirstOrDefault(t => t.Studies.Contains(refNo)) : null;
            string? leftOut = ThemeCoverage.LeftOutReason(thematic?.Codebook.Coverage, refNo, id => thematic!.Codebook.Themes.FirstOrDefault(t => t.Id == id)?.Name ?? id);
            notCited.Add(new UncodedStudy(refNo,
                uncodedReason != null ? $"not coded: {uncodedReason}" :
                leftOut != null ? leftOut :
                theme != null && theme.Studies.Count > ReviewWriter.CiteEveryUpTo ? $"coded under \"{theme.Name}\", a theme of {theme.Studies.Count} studies synthesised from those that report its claims most directly; not cited after peer review and citation repair" :
                theme != null ? $"coded under \"{theme.Name}\" but not cited after the fill pass, peer review and citation repair" :
                "not cited by the synthesis"));
        }
        if (thematic != null)
        {
            thematic.Codebook.NotCited = notCited;
            foreach (var cov in thematic.Codebook.Coverage)
            {
                if (!textOf.TryGetValue(cov.Field, out var finalText)) continue;
                cov.CitedFinal = ThematicSynthesis.CitedIn(finalText).Intersect(cov.Studies).ToList();
                cov.NotCited = cov.Studies.Except(cov.CitedFinal).ToList();
            }
            finalState.Stats.ThemesIdentified = useThematic ? thematic.Codebook.Themes.Count : 0;
            finalState.Stats.StudiesCoded = useThematic ? thematic.Codebook.CodedStudies.Count() : 0;
            finalState.Stats.CodingKappa = useThematic ? thematic.Codebook.SecondCoding?.Kappa : null;
            try
            {
                await File.WriteAllTextAsync(Path.Join(GetWorkspaceFolderPath(sessionId), "thematic-codebook.json"),
                    JsonSerializer.Serialize(thematic.Codebook, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex)
            {
                _log.LogWarning("Could not save thematic-codebook.json: {Message}", LogText.Sanitize(ex.Message));
            }
        }
        finalState.Stats.StudiesCitedInSynthesis = citedStudies.Count;
        string coverageSentence = RapidProfile.IsRapid(finalState.Method)
            ? ThematicSynthesis.CoverageSentence(citedStudies.Count, referenceCount, notCited, useThematic ? thematic?.Codebook : null, RapidBriefText.Citing)
            : ThematicSynthesis.CoverageSentence(citedStudies.Count, referenceCount, notCited, useThematic ? thematic?.Codebook : null);
        return new CoverageResult(textOf, citedStudies, notCited, coverageSentence);
    }

    private async Task WriteReportFilesAsync(ReportRun run, CitationCheck check, CoverageResult coverage)
    {
        var sessionId = run.SessionId;
        var finalState = run.State;
        var thematic = run.Thematic;
        bool useThematic = run.UseThematic;
        var sections = run.Sections;
        var closing = run.Closing;
        var artifact = run.Artifact;
        int referenceCount = run.ReferenceCount;
        var textOf = coverage.TextOf;
        var (citationStrips, supportChecks, initialSummary, supportSummary, repairs) = (check.Strips, check.Checks, check.Initial, check.Summary, check.Repairs);
        string Plain(string text, string field) => run.Plain(text, field);

        string tikzBlock = TikzDiagram.Checked(run.DraftIfWritten?.TikzBlock, GetWorkspaceFolderPath(sessionId));
        string fullSynthesisField = textOf["synthesisResultsItem"] + run.DraftIfWritten?.MermaidBlock + tikzBlock;
        string cleanDiscussionValidated = textOf["discussionItem"];
        foreach (var s in sections) s.Text = textOf[s.Field];
        await FinishArtifactAsync(run, textOf);

        try
        {
            string auditPath = Path.Join(GetWorkspaceFolderPath(sessionId), "citation-audit.json");
            var auditPayload = new
            {
                ReferenceListSize = referenceCount,
                InvalidMarkersStripped = citationStrips.Count,
                Details = citationStrips,
                InitialSupportSummary = initialSummary,
                CheckSteps = check.Steps,
                SupportSummary = supportSummary,
                Repairs = repairs,
                RemovedCitations = check.Removed,
                SenseChecks = check.Sense,
                StudiesCited = coverage.Cited.Count,
                FormattingChanges = run.FormattingChanges,
                NotCited = coverage.NotCited,
                SupportChecks = supportChecks
            };
            await File.WriteAllTextAsync(auditPath, JsonSerializer.Serialize(auditPayload, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            _log.LogWarning("Could not save citation-audit.json: {Message}", LogText.Sanitize(ex.Message));
        }

        string checkSentence = check.Steps?.Paragraph(supportSummary) ?? supportSummary.ToSentence();
        if (finalState.Stats.CitationsOutsideTheme > 0)
            checkSentence += " " + OutsideThemeSentence(finalState.Stats.CitationsOutsideTheme);

        var secondary = SecondaryStudy.In(finalState.Extractions);
        var reportObj = new PrismaReport
        {
            GeneratedAt = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC"),
            TitleItem = SearchAdequacy.Title(run.Title, finalState),
            AbstractItem = Plain(run.Abstract, "abstractItem"),
            RationaleItem = textOf["rationaleItem"],
            ObjectivesItem = run.Objectives,
            EligibilityItem = run.Methods.Eligibility,
            SourcesItem = string.Join(" ", new[] { run.Methods.Sources, BackgroundReferences.MethodsSentence(finalState.PriorReviews, finalState.BackgroundReferences ?? new()) }.Where(s => !string.IsNullOrEmpty(s))),
            SearchStrategyItem = run.Methods.Search,
            SelectionProcessItem = run.Methods.Selection,
            SynthesisResultsItem = fullSynthesisField,
            SynthesisSections = sections,
            SynthesisMethodsItem = ThematicSynthesis.MethodsText(useThematic ? thematic!.Codebook : thematic?.Codebook is { } fb ? new ThematicCodebook { FallbackReason = fb.FallbackReason } : null, Llm.DisplayName, Synthesis.RepairCitations, Llm.DisplayNameFor("citation-check"))
                + (artifact == null ? "" : artifact.Error == null
                    ? $" The {ArtifactKinds.All.First(k => k.Key == artifact.Requested).Label.ToLowerInvariant()} requested by the reviewer was built by the model from the finished results only, and the elements in it that cite a study were checked like the sentences of the report." + ArtifactLinks.MethodsSentence(artifact)
                    : $" The requested artifact could not be built: {artifact.Error}"),
            Artifact = artifact,
            CoverageSummary = coverage.Sentence,
            DiscussionItem = string.IsNullOrWhiteSpace(cleanDiscussionValidated) && useThematic && !RapidProfile.IsRapid(finalState.Method) ? DiscussionUnwrittenText : cleanDiscussionValidated,
            EvidenceLimitationsItem = closing == null ? "" : textOf["evidenceLimitationsItem"],
            ReviewLimitationsItem = string.Join(" ", new[]
            {
                MethodsSectionWriter.ReviewProcessLimitations(finalState, Llm.DisplayNameFor("screening"), Llm.DisplayName, Llm.DisplayNameFor(LlmOptions.SecondScreeningStage)),
                SearchAdequacy.LimitationSentence(finalState), Amstar2Checklist.Weaknesses(finalState, run.Answers != null && finalState.ResearchQuestions.Count > 0),
            }.Select(s => s.Trim()).Where(s => s.Length > 0)),
            ImplicationsItem = closing == null ? "" : textOf["implicationsItem"],
            FutureResearchItem = closing == null ? "" : textOf["futureResearchItem"],
            FutureResearchPoints = closing == null ? new() : ReviewWriter.PointsIn(closing.FuturePoints, textOf["futureResearchItem"]),
            ConclusionAnswersQuestions = closing != null && WritingProfile.Systematic.ConclusionAnswersQuestions,
            ConclusionItem = closing == null ? RapidProfile.IsRapid(finalState.Method) ? "" : ClosingUnwrittenText(run.UseThematic && thematic?.Evidence != null, run.Answers != null, run.AnswersFromEvidence) : textOf["conclusionItem"],
            ResearchAnswers = run.Answers == null ? new List<ResearchAnswer>() : finalState.ResearchQuestions
                .Select((question, i) => new ResearchAnswer { Number = i + 1, Question = question, Answer = textOf[$"researchAnswer{i + 1}"],
                    Note = SecondaryStudy.AnswerNote(textOf[$"researchAnswer{i + 1}"], secondary) })
                .ToList(),
            BiasAssessmentItem = (MethodsSectionWriter.DataAndAppraisal(finalState.Extractions ?? new List<StudyExtraction>(), Llm.DisplayName,
                RecordingChatCompletionService.TemperatureText(run.Chat, "extraction")) + " " +
                ReferenceEnrichmentText.Sentence(ReferenceEnrichmentText.Load(GetWorkspaceFolderPath(sessionId)), "included study", "included studies") + " " +
                ReferenceRealityText.Sentence(ReferenceRealityText.Load(GetWorkspaceFolderPath(sessionId))) + " " +
                SecondaryStudy.MethodsSentence(secondary)).Trim(),
            ProtocolItem = MethodsSectionWriter.Protocol(finalState.ProtocolSha256, finalState.Timestamp, finalState.ResearchQuestions is { Count: > 0 }),
            SupportItem = _supportStatement,
            ProtocolHash = finalState.ProtocolHash,
            CitationCheckSummary = checkSentence,
            AvailabilityItem = $"The code of the tool is openly available at {ToolVersion.RepositoryUrl}. {ToolVersion.PaperSentence(ToolVersion.Current)} The run archive contains the protocol, the raw source responses, the screening ledger, the extraction and appraisal data, the thematic codebook, every model call's fingerprint and a manifest.json with the SHA-256 fingerprint of every file. The run archive to share, made for a public repository such as Zenodo or OSF, leaves out the downloaded papers without an open licence, the raw answers of licensed databases and the model call log, holds no abstracts from licensed databases and shortens long quotes; its deposit.json lists every file left out or changed with its SHA-256 in the full archive, which the review's owner keeps. Journal quartiles are taken from the SCImago Journal Rank (SJR) data (https://www.scimagojr.com)."
        };

        string ledgerPath = Path.Join(GetWorkspaceFolderPath(sessionId), "stylistic-transformation-ledger.json");
        await File.WriteAllTextAsync(ledgerPath, JsonSerializer.Serialize(run.Deltas, new JsonSerializerOptions { WriteIndented = true }));

        await File.WriteAllTextAsync(GetReportFilePath(sessionId), JsonSerializer.Serialize(reportObj, new JsonSerializerOptions { WriteIndented = true }));
    }
}
