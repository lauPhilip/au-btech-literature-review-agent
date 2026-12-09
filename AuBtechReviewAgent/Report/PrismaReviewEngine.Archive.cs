using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

#pragma warning disable SKEXP0070
using Microsoft.SemanticKernel.Connectors.MistralAI;

namespace AuBtechReviewAgent;

// The systematic review's downloadable archive: main.tex, the bibliography (references.bib and references.ris for the
// included studies, screened.ris for every screened record with its decision), ledgers and the files only this review
// generates; the core (RunArchive.cs) adds the run folder's files, the source texts and answers, and manifest.json with
// the SHA-256 of everything. It is called with the invariant culture. main.tex is built in memory and written straight
// into the zip; it used to go through a temporary file that every download deleted, so two people downloading at once
// could delete each other's main.tex.
//
// The paper fills the shared ReviewPaper with the systematic review's own parts, all drawn in code: its PRISMA method
// items, data figures and tables, the evidence map and the artifact (a diagram the model wrote is checked and drawn
// again in code, and one that fails is left out, #538). Table A.1 and the bibliography follow the reference numbers the
// synthesis cites; older runs have reference number 0 everywhere and keep their order. The reviewer's research
// questions open the method; the citation check sits with the other methods, not in the discussion (#679); PRISMA 2020
// items 12 to 14 say plainly what the tool does not do; the certainty of each answer is rated in code (items 15 and
// 22), and items 23b to 23d follow the general interpretation under their own headings. The declarations follow the
// order and headings of the report page (#169), then the statement on AI use and the declarations only the authors can
// make. Before the PRISMA 2020 checklist, which ends the paper, come RAISE, the PRISMA-S checklist, the nine SWiM items
// mapped to where they are reported, and the review's own appraisal against AMSTAR 2 and ROBIS.
//
// The Conclusion answers the research questions in turn as prose (#968); a run made before that, or whose closing could
// not be written, prints each question and its answer. The prose ends on the certainty sentence written in code from
// certainty.json (#987), with a certainty phrase after each answer and a sentence when it cites a secondary study; the
// sensitivity sentences are repeated only when an answer names no certainty of its own, since the results already print
// them (#811). A run that was interrupted, failed or was cancelled opens main.tex with a notice naming the step it
// stopped at (#981). The reference list and its exports end with the earlier reviews the introduction cites (#1025).
// A rapid run (decision 0021) is labelled a rapid review and set as a short brief (PaperLatex.Brief.cs): the five-sentence
// summary in place of the abstract, the scope, the method box and the evidence table, all written in code, and the gaps
// written in code (RapidBriefText) in place of a conclusion. Its appendix leaves out the PRISMA 2020 for Abstracts table,
// since the summary takes the abstract's place, and adds the six PRISMA-RR items (PrismaRrChecklist, #1443, #1448).
public partial class PrismaReviewEngine
{
    private static string EscapeLatexText(string input) => PaperLatex.Escape(input);

    public string? ExportReferences(Guid sessionId, string format)
    {
        var state = LoadState(sessionId);
        if (state == null) return null;
        return format switch
        {
            "ris" => BibliographyExporter.ToRis(state.SynthesizedRecords.Concat(state.BackgroundReferences ?? new())),
            "screened" => BibliographyExporter.ToScreenedRis(state.Phases.Screening,
                state.SynthesizedRecords.GroupBy(r => r.PaperId).ToDictionary(g => g.Key, g => g.First().ReferenceNumber)),
            _ => BibliographyExporter.ToBibTeX(state.SynthesizedRecords.Concat(state.BackgroundReferences ?? new())),
        };
    }

    private List<(string Path, byte[] Content)> BuildGeneratedFiles(Guid sessionId, PrismaReport report, List<IncludedPaperMetricRow> records, ReviewState? state)
    {
        records = records.OrderBy(r => r.ReferenceNumber).ToList();

        string rawSynthesis = report.SynthesisResultsItem ?? "";
        string textSynthesisOnly = Regex.Replace(rawSynthesis, @"\[MERMAID_START\].*?\[MERMAID_END\]", "", RegexOptions.Singleline);
        textSynthesisOnly = Regex.Replace(textSynthesisOnly, @"\[TIKZ_START\].*?\[TIKZ_END\]", "", RegexOptions.Singleline).Trim();

        var (tikzDiagram, tikzProblem) = TikzDiagram.BlockIn(rawSynthesis) is string tikzCode ? TikzDiagram.Check(tikzCode) : (null, null);

        var methods = new List<PaperSection>
        {
            new(ReportHeadings.Eligibility, report.EligibilityItem ?? ""),
            new(ReportHeadings.Sources, report.SourcesItem ?? ""),
            new(ReportHeadings.Search, report.SearchStrategyItem ?? ""),
            new(ReportHeadings.Selection, report.SelectionProcessItem ?? ""),
            new(ReportHeadings.DataCollection, report.BiasAssessmentItem ?? ""),
        };
        if (!string.IsNullOrWhiteSpace(report.SynthesisMethodsItem)) methods.Add(new(ReportHeadings.SynthesisMethods, report.SynthesisMethodsItem));
        if (!string.IsNullOrWhiteSpace(report.CitationCheckSummary)) methods.Add(new(ReportHeadings.CitationCheck, report.CitationCheckSummary));
        var certainty = SystematicCertainty.Assess(report, state?.ThematicSynthesis, state?.Extractions);
        if (certainty != null) methods.Add(new(ReportHeadings.Certainty, certainty.Method));
        methods.Add(new(MethodsSectionWriter.NotAssessedHeading, MethodsSectionWriter.NotAssessed(certainty != null)));
        var questions = state?.ResearchQuestions ?? new List<string>();
        if (questions.Count > 0)
            methods.Insert(0, new PaperSection(ReportHeadings.ResearchQuestions, "", string.Join("", questions.Select((q, i) =>
                $"\\noindent\\textbf{{RQ{i + 1}.}} {EscapeLatexText(q)}\\par{Environment.NewLine}"))));

        string dataLatex = DataFiguresLatex(records, state);
        string appendixLatex = AppendixLatex(records, state, out var appendixTables);

        var resultsLatex = new List<string>();
        if (state?.ThematicSynthesis is { Themes.Count: > 0 } book && (report.SynthesisSections?.Count ?? 0) > 0)
            resultsLatex.Add(EvidenceMapTable(book));
        if (report.Artifact is { Error: null } artifact)
            resultsLatex.Add(ArtifactLatex(artifact));
        if (certainty != null) resultsLatex.Add(CertaintyLatex.Table(certainty));
        if (tikzDiagram != null)
            resultsLatex.Add(string.Join("", new[]
            {
                @"\begin{figure}[H]", @"\centering", @"\resizebox{\linewidth}{!}{%", tikzDiagram.ToLatex().TrimEnd(), @"}",
                $@"\caption{{{ReportHeadings.Diagram}}}", @"\end{figure}",
            }.Select(line => line + Environment.NewLine)));
        else if (tikzProblem != null)
            resultsLatex.Add("% A diagram the model wrote was left out: it did not pass the check in code (diagram-check.json)." + Environment.NewLine);

        var discussionNotes = new List<PaperSection>();
        void Note(string heading, string? text) { if (!string.IsNullOrWhiteSpace(text)) discussionNotes.Add(new(heading, text)); }
        Note(ReportHeadings.EvidenceLimitations, report.EvidenceLimitationsItem);
        Note(ReportHeadings.ReviewLimitations, report.ReviewLimitationsItem);
        Note(ReportHeadings.Implications, report.ImplicationsItem);
        Note(ReportHeadings.FutureResearch, report.FutureResearchItem);
        if (!string.IsNullOrWhiteSpace(state?.HumanScreeningReviewOutcome)) discussionNotes.Add(new(ReportHeadings.HumanReview, state!.HumanScreeningReviewOutcome!));

        var declarations = new List<PaperSection>
        {
            new(ReportHeadings.Registration, string.IsNullOrWhiteSpace(report.ProtocolItem) ? NoProtocolText : report.ProtocolItem),
            new(ReportHeadings.Funding, PaperDeclarations.Funding(report.SupportItem)),
            new(ReportHeadings.Availability, report.AvailabilityItem ?? ""),
        };
        string aiMethods = "";
        var calls = AiUseSteps.Load(GetWorkspaceFolderPath(sessionId));
        if (state != null)
        {
            aiMethods = AiUseStatement.Methods(state, sessionId, LoadReportEdits(sessionId), report.Artifact, calls);
            declarations.Add(new(ReportHeadings.AiUse, aiMethods));
        }
        declarations.AddRange(PaperDeclarations.Placeholders());
        if (state != null)
            appendixLatex += PaperDeclarations.PublisherVariantsLatex(AiUseStatement.Used(state), AiUseStatement.Purpose, AiUseStatement.Short(state), AiUseStatement.Methods(state, sessionId, LoadReportEdits(sessionId), report.Artifact) + AiUseStatement.StepsPointer);

        string title = (report.TitleItem ?? "Systematic Review Manuscript").Replace("[Source Context Anchor 1]", "").Trim();
        int nextTable = int.Parse(appendixTables.Next[2..]);
        string? abstractTable = null;
        if (state != null && !RapidProfile.IsRapid(state.Method) && AbstractChecklist.IsStructured(report.AbstractItem))
        {
            abstractTable = $"Table A.{nextTable}";
            appendixLatex += AbstractChecklist.Latex(AbstractChecklist.Rows(new AbstractChecklistFacts
            {
                Title = title,
                IsPilot = SearchAdequacy.IsPilot(state),
                SearchDated = state.SearchLogs.Count > 0 && state.Timestamp != default,
                IncludedStudies = records.Count,
                Appraised = state.Extractions?.Any(e => e.Error == null && e.Appraisal.Count > 0) == true,
                FundingDeclared = PaperDeclarations.Funding(report.SupportItem) != PaperDeclarations.ToComplete,
            }), $"tab:A.{nextTable++}", EscapeLatexText);
        }
        if (state != null)
        {
            appendixLatex += RaiseChecklist.Latex(RaiseChecklist.Rows(RaiseFacts.From(state, AiUseSteps.DatedSteps(AiUseSteps.From(calls)), !string.IsNullOrWhiteSpace(report.ProtocolItem),
                !string.IsNullOrWhiteSpace(report.ReviewLimitationsItem))), $"tab:A.{nextTable++}", EscapeLatexText);
            appendixLatex += PrismaSChecklist.Latex(PrismaSChecklist.Rows(PrismaSFacts.From(state, appendixTables.Search, appendixTables.Counts, appendixTables.Seed)),
                $"tab:A.{nextTable++}", EscapeLatexText);
            var swim = SwimFacts.ForReport(state.ThematicSynthesis, report, records.Count, certainty != null, appendixTables.Extraction, appendixTables.Appraisal);
            int at = methods.FindIndex(m => m.Heading == ReportHeadings.SynthesisMethods);
            if (at >= 0) methods.Insert(at + 1, new(SwimChecklist.Heading, SwimChecklist.Methods(swim)));
            appendixLatex += SwimChecklist.Latex(SwimChecklist.Rows(swim), $"tab:A.{nextTable++}", EscapeLatexText);
            var amstarFacts = AmstarFacts.From(state, records.Count, !string.IsNullOrWhiteSpace(report.ProtocolItem), certainty != null,
                PaperDeclarations.Funding(report.SupportItem) != PaperDeclarations.ToComplete, appendixTables.Search, appendixTables.Extraction, appendixTables.Appraisal);
            appendixLatex += Amstar2Checklist.Latex(Amstar2Checklist.Rows(amstarFacts), amstarFacts, $"tab:A.{nextTable++}", EscapeLatexText);
            if (LivingPaperText.VersionOf(state) != null)
                appendixLatex += LivingPaperText.HistoryLatex(state, LivingChain.Read(GetWorkspaceFolderPath(sessionId)), $"tab:A.{nextTable++}", EscapeLatexText);
            if (RapidProfile.IsRapid(state.Method))
                appendixLatex += PrismaRrChecklist.Latex(PrismaRrChecklist.Rows(PrismaRrFacts.From(state)), $"tab:A.{nextTable++}", EscapeLatexText);
        }
        appendixLatex += PrismaChecklist.Latex(PrismaChecklist.Rows(new PrismaChecklistFacts
        {
            AbstractTable = abstractTable,
            Title = title,
            IsPilot = SearchAdequacy.IsPilot(state),
            HasResearchQuestions = questions.Count > 0,
            HasSynthesisMethods = !string.IsNullOrWhiteSpace(report.SynthesisMethodsItem),
            HasCertainty = certainty != null,
            IncludedStudies = records.Count,
            HasEvidenceMap = state?.ThematicSynthesis is { Themes.Count: > 0 } && (report.SynthesisSections?.Count ?? 0) > 0,
            ExtractionTable = appendixTables.Extraction,
            AppraisalTable = appendixTables.Appraisal,
            SearchTable = appendixTables.Search,
            HasProtocol = !string.IsNullOrWhiteSpace(report.ProtocolItem),
            FundingDeclared = PaperDeclarations.Funding(report.SupportItem) != PaperDeclarations.ToComplete,
            HasEvidenceLimitations = ReviewWriter.IsWrittenPart(report.EvidenceLimitationsItem),
            HasReviewLimitations = !string.IsNullOrWhiteSpace(report.ReviewLimitationsItem),
            HasImplications = ReviewWriter.IsWrittenPart(report.ImplicationsItem),
            HasFutureResearch = ReviewWriter.IsWrittenPart(report.FutureResearchItem),
            EvidenceLimitationsUnwritten = ReviewWriter.IsUnwrittenPart(report.EvidenceLimitationsItem),
            ImplicationsUnwritten = ReviewWriter.IsUnwrittenPart(report.ImplicationsItem),
            FutureResearchUnwritten = ReviewWriter.IsUnwrittenPart(report.FutureResearchItem),
            Brief = RapidProfile.IsRapid(state?.Method),
        }), $"tab:A.{nextTable}", EscapeLatexText);
        var listed = records.Concat(state?.BackgroundReferences ?? new()).ToList();
        string bibtex = BibliographyExporter.ToBibTeX(listed);
        bool hasProtocol = File.Exists(Path.Join(GetWorkspaceFolderPath(sessionId), "protocol.md"));
        bool rapid = RapidProfile.IsRapid(state?.Method);
        var living = LivingPaperText.Part(state, records);
        var paper = new ReviewPaper
        {
            UnfinishedNotice = UnfinishedNotice(state),
            KindLabel = living != null ? LivingPaperText.KindLabel : rapid ? "AI-GENERATED RAPID REVIEW" : SearchAdequacy.IsPilot(state) ? "AI-GENERATED PILOT SYSTEMATIC SEARCH" : "AI-GENERATED SYSTEMATIC LITERATURE REVIEW",
            Title = living != null ? LivingPaperText.Title(title, living.Version) : title,
            ProtocolHash = string.IsNullOrWhiteSpace(report.ProtocolHash) ? "not recorded" : report.ProtocolHash,
            Keywords = state == null ? Array.Empty<string>() : ArticleKeywords.From(state.SearchQuery,
                state.SearchPerspectives.Count > 0 ? state.SearchPerspectives : new List<string> { state.SearchQuery },
                state.ThematicSynthesis?.Themes.Select(t => t.Name)),
            GeneratedAt = report.GeneratedAt ?? DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC"),
            Models = AiMarking.Clean(new[] { state?.RunSettings?.Model, state?.RunSettings?.FastModel, state?.RunSettings?.SecondScreenerModel }),
            Abstract = rapid && state != null ? RapidSummaryText.Summary(state, report.AbstractItem, state.ThematicSynthesis is { Themes.Count: > 0 } && (report.SynthesisSections?.Count ?? 0) > 0) : report.AbstractItem ?? "",
            Rationale = report.RationaleItem ?? "",
            Objectives = report.ObjectivesItem ?? "",
            Methods = methods,
            DataHeading = ReportHeadings.Studies,
            DataText = (MethodsSectionWriter.IncludedSet(records) + " " + MethodsSectionWriter.AppendixPointer(records.Count, state?.Extractions)).Trim(),
            DataLatex = dataLatex,
            ResultsText = textSynthesisOnly,
            ResultsOverviewHeading = ReportHeadings.Overview,
            Themes = (report.SynthesisSections ?? new List<SynthesisSection>()).Select(x => new PaperSection(x.Heading, x.Text)).ToList(),
            CoverageNote = report.CoverageSummary,
            Answers = AnswersSection(report, certainty),
            ResultsLatex = resultsLatex,
            DiscussionHeading = rapid ? "Limitations" : "Discussion",
            Discussion = report.DiscussionItem ?? "",
            DiscussionOpeningHeading = ReportHeadings.Interpretation,
            DiscussionNotes = discussionNotes,
            Summary = rapid ? null : ConclusionSection(report, certainty),
            Conclusion = rapid ? new PaperSection(RapidBriefText.GapsHeading, RapidBriefText.Gaps(state?.ThematicSynthesis, records.Count)) : null,
            Declarations = declarations,
            References = listed.Select(r => r.ApaCitation).ToList(),
            AppendixLatex = appendixLatex,
            ReferenceKeys = PaperLatex.BibKeys(bibtex),
            Article = ArticleInfo.ForSystematic(sessionId, state, report, title, report.AbstractItem ?? "", hasProtocol),
            Living = living,
            Brief = rapid && state != null ? new RapidBrief(RapidSummaryText.Scope(state), RapidShortcutText.Latex(state, EscapeLatexText), RapidEvidenceTable.Latex(state.Extractions, EscapeLatexText)) : null,
        };

        var generated = new List<(string Path, byte[] Content)>();
        void AddText(string name, string content) => generated.Add((name, new UTF8Encoding(false).GetBytes(content)));

        AddText("main.tex", PaperLatex.Build(paper));
        AddText("references.bib", bibtex);
        if (certainty != null) AddText(CertaintyFile.FileName, JsonSerializer.Serialize(certainty, new JsonSerializerOptions { WriteIndented = true }));
        AddText("references.ris", BibliographyExporter.ToRis(listed));
        if (state != null)
            AddText("screened.ris", BibliographyExporter.ToScreenedRis(state.Phases.Screening,
                records.GroupBy(r => r.PaperId).ToDictionary(g => g.Key, g => g.First().ReferenceNumber)));
        return generated;
    }

    public const string AnswersHeading = ReportHeadings.Answers;

    private static string AnswerLines(IEnumerable<ResearchAnswer> answers, CertaintyFile? certainty)
    {
        var latex = new StringBuilder();
        foreach (var a in answers)
        {
            string phrase = certainty?.Answers.FirstOrDefault(c => c.Number == a.Number)?.Phrase is { } p ? " " + EscapeLatexText(p) : "";
            latex.AppendLine($"\\noindent\\textbf{{RQ{a.Number}. {EscapeLatexText(a.Question)}}} {EscapeLatexText(a.Answer)}{phrase}\\par\\smallskip");
            if (!string.IsNullOrWhiteSpace(a.Note)) latex.AppendLine($"\\noindent{{\\small\\itshape {EscapeLatexText(a.Note)}}}\\par\\smallskip");
        }
        return latex.ToString();
    }

    private static PaperSection? AnswersSection(PrismaReport report, CertaintyFile? certainty)
    {
        if (!report.ConclusionAnswersQuestions || string.IsNullOrWhiteSpace(report.ConclusionItem)) return null;
        var answers = (report.ResearchAnswers ?? new List<ResearchAnswer>()).Where(a => !string.IsNullOrWhiteSpace(a.Answer)).ToList();
        return answers.Count == 0 ? null : new PaperSection(AnswersHeading, "", AnswerLines(answers, certainty));
    }

    private PaperSection? ConclusionSection(PrismaReport report, CertaintyFile? certainty = null)
    {
        if (string.IsNullOrWhiteSpace(report.ConclusionItem)) return null;
        if (report.ConclusionAnswersQuestions) return new PaperSection("Conclusion", EvidenceCertainty.AfterConclusion(report.ConclusionItem, certainty));
        if (report.ResearchAnswers is not { Count: > 0 } answers) return new PaperSection("Conclusion", report.ConclusionItem);
        var latex = new StringBuilder(AnswerLines(answers, certainty));
        bool eachNamesCertainty = certainty != null && answers.All(a => !string.IsNullOrEmpty(certainty.Answers.FirstOrDefault(c => c.Number == a.Number)?.Phrase));
        if (certainty != null && !eachNamesCertainty && EvidenceCertainty.Summary(certainty.Answers, certainty.Rule) is { Length: > 0 } held)
            latex.AppendLine($"\\noindent {EscapeLatexText(held)}\\par\\smallskip");
        latex.AppendLine(EscapeLatexText(report.ConclusionItem));
        return new PaperSection("Conclusion", report.ConclusionItem, latex.ToString());
    }

    public static string? UnfinishedNotice(ReviewState? state)
    {
        string? stage = state?.Stats.ProcessingStage;
        string? how = stage switch { RunStages.StageInterrupted => "was interrupted", RunStages.StageFailed => "stopped with an error", RunStages.StageCancelled => "was cancelled", _ => null };
        if (how == null) return null;
        string at = RunStepFile.StepTitle(state!.Stats, stage!) is { } step ? $" at the {step} step" : "";
        return $"This review did not finish. The run {how}{at}, so the parts it did not reach read \"Pending\". This file is a record of the run, not a finished review.";
    }
}
