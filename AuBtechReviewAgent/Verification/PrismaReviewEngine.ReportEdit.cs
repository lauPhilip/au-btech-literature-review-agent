using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The checked editor of a finished systematic report: the reviewer rewrites one sentence, its citations are checked again
// against the source text kept from the run, and the edit is kept with the verdicts in report-edits.json. The run's own
// files are never changed; the report page, main.tex and the API put the edits in place when they read the report
// (ReportEdits.Apply). Only the browser holding the run's edit key can edit, as with notes and re-checks; a run made before
// edit keys can be edited by anyone with the link, and the edit says so. Each edit costs one cheap model call per cited
// study on the server's key, and a run gets MaxReportEditsPerRun edits. Every citation in an edit gets exactly one verdict
// on file, whatever the model answered; a citation that is not fully supported is kept and marked, as in the generated
// text. The parts written in code from the run's record cannot be edited, and a refused edit throws ReportEditException
// with a plain reason. The check runs on the provider of the reviewer's own key when they gave one (ModelChoice, #1366).
//
// The cited study is read as the run read it: the abstract from the ledger and, only when the run had the full text, that
// text read again from the copy kept in the run folder and cleaned as the run cleaned it. An abstract-only study stays
// abstract-only: unlike a re-check, an edit does not look for a new copy. An undo takes back the newest edit of one
// sentence that is still in force, with no model call: the sentence gets back the text and verdicts it had before, and the
// undo is kept as one more entry.
public partial class PrismaReviewEngine
{
    public const int MaxReportEditsPerRun = 100;

    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> EditLocks = new();

    public sealed class ReportEditException(string message) : Exception(message);

    public ReportEditLog LoadReportEdits(Guid runId) => ReportEditLog.Load(GetWorkspaceFolderPath(runId));

    public async Task<ReportEdit> EditReportSentenceAsync(Guid runId, string field, int sentenceIndex, string? text,
        UserApiKeys? userKeys = null, string? editKey = null)
    {
        var (gate, state, report, log) = await OpenForEditAsync(runId, editKey);
        try
        {
            if (log.Edits.Count(e => e.Action == ReportEdit.Edited) >= MaxReportEditsPerRun)
                throw new ReportEditException($"This run has used its {MaxReportEditsPerRun} edits.");
            string current = CurrentFieldText(report, log, field);
            int referenceCount = state.SynthesizedRecords.Count == 0 ? 0 : Math.Max(state.SynthesizedRecords.Count, state.SynthesizedRecords.Max(r => r.ReferenceNumber));
            var (sentence, error) = ReportEdits.Prepare(current, sentenceIndex, text, referenceCount);
            if (sentence == null) throw new ReportEditException(error!);
            var span = ReportEdits.SentenceSpans(current)[sentenceIndex];

            var references = CitationSupportChecker.ReferencesIn(sentence);
            var checks = new List<CitationSupportResult>();
            if (references.Count > 0)
            {
                string workspace = GetWorkspaceFolderPath(runId);
                var sources = new List<ReferencedPaper>();
                var findings = new Dictionary<int, IReadOnlyList<string>>();
                foreach (int reference in references)
                {
                    if (await KeptSourceAsync(state, workspace, reference) is { } source) sources.Add(source);
                    var extraction = state.Extractions?.FirstOrDefault(e => e.ReferenceNumber == reference);
                    if (extraction != null) findings[reference] = ThematicSynthesis.VerifiedFindings(extraction).Select(f => f.Finding.Quote).ToList();
                }
                string modelKey = UseModelOrServer(userKeys);
                IChatCompletionService chat = ChatFactory != null ? ChatFactory(modelKey) : LlmFactory.CreateForReview(Llm, modelKey);
                checks = await Grounding.CheckEditAsync(chat, new CitedSentence(field, sentenceIndex, sentence, references), sources, findings);
                checks = references.Select(r => checks.FirstOrDefault(c => c.Reference == r) ?? new CitationSupportResult
                {
                    Field = field, SentenceIndex = sentenceIndex, Sentence = sentence, Reference = r,
                    Verdict = CitationSupportChecker.Unverifiable, EvidenceBasis = "none", Reason = "The check gave no verdict for this citation.",
                    AttributedText = CitationSupportChecker.AttributedClause(sentence, r),
                }).ToList();
            }

            var edit = new ReportEdit(log.Edits.Count + 1, ReportEdit.Edited, field, sentenceIndex, current.Substring(span.Start, span.Length),
                sentence, DateTime.UtcNow, EditorOf(runId), checks, references.Count > 0 ? Llm.DisplayNameFor("citation-check") : "",
                RecordingChatCompletionService.AppVersion.Split('+')[0]);
            log.Edits.Add(edit);
            await log.SaveAsync(GetWorkspaceFolderPath(runId));
            _log.LogInformation("Run {RunId}: sentence {Index} of {Field} edited; {Count} citations checked again", runId, sentenceIndex, field, checks.Count);
            return edit;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<ReportEdit> UndoReportEditAsync(Guid runId, string field, int sentenceIndex, string? editKey = null)
    {
        var (gate, _, _, log) = await OpenForEditAsync(runId, editKey);
        try
        {
            var stack = log.Stack(field, sentenceIndex);
            if (stack.Count == 0) throw new ReportEditException("This sentence has no edit to undo.");
            var undone = stack[^1];
            var restored = stack.Count > 1 ? stack[^2].Checks : new List<CitationSupportResult>();
            var entry = new ReportEdit(log.Edits.Count + 1, ReportEdit.Undone, field, sentenceIndex, undone.After, undone.Before,
                DateTime.UtcNow, EditorOf(runId), restored, "", RecordingChatCompletionService.AppVersion.Split('+')[0], undone.Number);
            log.Edits.Add(entry);
            await log.SaveAsync(GetWorkspaceFolderPath(runId));
            _log.LogInformation("Run {RunId}: edit {Number} of {Field} undone", runId, undone.Number, field);
            return entry;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<(SemaphoreSlim Gate, ReviewState State, PrismaReport Report, ReportEditLog Log)> OpenForEditAsync(Guid runId, string? editKey)
    {
        if (!CanEdit(runId, editKey)) throw new ReportEditException("Only the browser that started this run can edit its report.");
        var gate = EditLocks.GetOrAdd(runId, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(TimeSpan.Zero)) throw new ReportEditException("Another edit of this report is being checked. Try again in a moment.");
        try
        {
            if (Coordinator.ActiveRunIds.Contains(runId)) throw new ReportEditException("The run is still going; its report can be edited once it has finished.");
            var state = LoadState(runId) ?? throw new ReportEditException("This run could not be found. It may have expired and been deleted.");
            if (state.Stats.ProcessingStage != RunStages.StageComplete) throw new ReportEditException("Only the report of a finished run can be edited.");
            string path = GetReportFilePath(runId);
            PrismaReport? report = null;
            try { if (File.Exists(path)) report = JsonSerializer.Deserialize<PrismaReport>(await File.ReadAllTextAsync(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }); }
            catch (JsonException) { report = null; }
            if (report == null) throw new ReportEditException("This run has no report to edit.");
            return (gate, state, report, LoadReportEdits(runId));
        }
        catch
        {
            gate.Release();
            throw;
        }
    }

    private static string CurrentFieldText(PrismaReport report, ReportEditLog log, string field)
    {
        if (!ReportEdits.IsEditable(field))
            throw new ReportEditException("This part is written in code from the run's record and cannot be edited: the method, the counts, the flow diagram, the references and the statement on AI use stay as the run wrote them.");
        string text = ReportEdits.FieldText(report, field) ?? throw new ReportEditException("This part is not in the report.");
        var sentences = log.Current().Values.Where(e => e.Field == field).ToDictionary(e => e.SentenceIndex, e => e.After);
        return ReportEdits.Apply(text, sentences);
    }

    private string EditorOf(Guid runId) => HasOwner(runId) ? "run owner (edit key)" : "anyone with the link (run made before edit keys)";

    private async Task<ReferencedPaper?> KeptSourceAsync(ReviewState state, string workspace, int reference)
    {
        var record = state.SynthesizedRecords.FirstOrDefault(r => r.ReferenceNumber == reference);
        if (record == null) return null;
        var screening = state.Phases.Screening.FirstOrDefault(l => l.PaperId == record.PaperId);
        var paper = new AcademicPaper(record.PaperId, record.Title, screening?.Abstract ?? "", record.Year > 0 ? record.Year.ToString() : "",
            record.Authors, record.VenueName, record.Doi, record.Url);
        IReadOnlyList<DocumentChunk> chunks = Array.Empty<DocumentChunk>();
        bool kept = state.FullTextSources.TryGetValue(record.PaperId, out var had) && !had.StartsWith("none", StringComparison.Ordinal);
        if (kept)
        {
            try
            {
                var fullText = FullTextFetcher != null
                    ? await FullTextFetcher(paper, workspace)
                    : await FullTextDownloader.IngestAndChunkPaperAsync(paper, workspace, OpenSources.ContactEmail);
                chunks = HiddenText.CleanChunks(fullText.Chunks).Chunks;
            }
            catch (Exception ex)
            {
                _log.LogInformation("Kept full text for an edit check not readable: {Message}", LogText.Sanitize(ex.Message));
            }
        }
        return new ReferencedPaper(reference, record.PaperId, record.Title, paper.Abstract, chunks);
    }
}
