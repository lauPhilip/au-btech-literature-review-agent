using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Runs a planned multivocal review from where it stands to the synthesis, without a click between the steps, as the
// systematic review runs (MLR block H): search, screening, quality, the map (the model's proposal is used as proposed),
// extraction, synthesis, the reference enrichment of the formal pool, the references written in code (references.bib,
// references.ris and screened.ris, G-6) and then the writing and the citation check of the paper (MultivocalWriter),
// which cites the references by their numbers. Each step is the module's own service, so every step keeps its checks
// and writes its files as before; the runner only decides which step comes next from the run's stage. Each pass of the
// loop runs the step the stage asks for and moves the stage on, so the loop ends once the citations are checked; a
// bound guards against a stage that does not move. A search stopped by the server starts again from the planned stage.
//
// It runs on the server, so closing the page does not stop it, and a page whose listener fails does not stop it either.
// A step that fails stops the run where it is; starting it again continues from that step, and decisions already made
// come from the cache. Before each step a run-step file is saved, as a trace if the server stops (#980). Each step
// catches its own model failures, so a refused key is asked about after the step (#983). With a chat factory, every
// model call of a start goes through one recording service (LlmRecording), labelled with the step, and is added to the
// run's llm-calls.json after each step; the log is a by-product and never stops the run. The answers the code rejected
// are added to llm-answers.json.gz after each step in the same way (#1367, decision 0022), after those of earlier starts.
// A multivocal run has no developer-token path, so KeepAllAnswers stands in for it: set on a development server (a
// developer's own machine, where multivocal runs are made for replay), it keeps every answer; otherwise only rejected ones. The metrics of a run checked
// in this start come from its files and the call log written after the last step.
//
// The status of a run on this server holds the step it is on, its last progress line, why it stopped, and when this
// start began and ended (for the elapsed time on the page). Progress<T> posts its lines to the thread pool, so a line
// can arrive after the step or the whole run has ended; it then changes nothing, and it keeps the name of the step that
// sent it. Before, a late line overwrote "Done" with "running" (seen in CI). Starting in the background is refused when
// the run is running already, the key does not fit or the line refused it.
public sealed record MultivocalRunStatus(bool Running, string Step, string? Progress, string? Error, DateTime? StartedUtc = null, DateTime? EndedUtc = null);

public sealed partial class MultivocalRunner
{
    private static ILogger _log => AppLog.For("AuBtechReviewAgent.MultivocalRunner");

    private readonly RunStore _runs;
    private readonly MultivocalSearcher _searcher;
    private readonly MultivocalScreener _screener;
    private readonly MultivocalQualityAssessor _quality;
    private readonly MultivocalMapper _mapper;
    private readonly MultivocalExtractor _extractor;
    private readonly MultivocalSynthesiser _synthesiser;
    private readonly MultivocalPages _pages;
    private readonly MultivocalWriter? _writer;
    private readonly Func<IChatCompletionService>? _chat;
    private readonly string _model;
    private readonly ConcurrentDictionary<Guid, MultivocalRunStatus> _status = new();

    public event Action<Guid>? Changed;

    public bool KeepAllAnswers { get; init; }

    public MultivocalRunner(RunStore runs, MultivocalSearcher searcher, MultivocalScreener screener, MultivocalQualityAssessor quality,
        MultivocalMapper mapper, MultivocalExtractor extractor, MultivocalSynthesiser synthesiser, MultivocalPages pages, MultivocalWriter? writer = null,
        Func<IChatCompletionService>? chat = null, string model = "")
    {
        _chat = chat;
        _model = model;
        _pages = pages;
        _writer = writer;
        _runs = runs;
        _searcher = searcher;
        _screener = screener;
        _quality = quality;
        _mapper = mapper;
        _extractor = extractor;
        _synthesiser = synthesiser;
    }

    public MultivocalRunStatus? StatusOf(Guid runId) => _status.TryGetValue(runId, out var status) ? status : null;

    public bool IsRunning(Guid runId) => StatusOf(runId)?.Running == true;

    public static bool HasStepsLeft(string? stage) => stage is not (null or "" or MultivocalWriter.StageChecked);

    public bool Start(Guid runId, string? editKey, string? client = null)
    {
        if (!_runs.CanEdit(runId, editKey)) return false;
        if (!TrySet(runId, new MultivocalRunStatus(true, "Starting", null, null, DateTime.UtcNow))) return false;
        if (!Admit(runId, client)) return false;
        _ = Task.Run(() => RunInLineAsync(runId, editKey));
        return true;
    }

    public async Task RunAsync(Guid runId, string? editKey)
    {
        if (!_runs.CanEdit(runId, editKey)) throw new InvalidOperationException("Only the browser that planned this run can run it.");
        if (!TrySet(runId, new MultivocalRunStatus(true, "Starting", null, null, DateTime.UtcNow))) throw new InvalidOperationException("This run is running already.");
        await RunInLineAsync(runId, editKey);
    }

    private bool TrySet(Guid runId, MultivocalRunStatus status)
    {
        while (true)
        {
            if (_status.TryGetValue(runId, out var current))
            {
                if (current.Running) return false;
                if (_status.TryUpdate(runId, status, current)) break;
            }
            else if (_status.TryAdd(runId, status)) break;
        }
        Changed?.Invoke(runId);
        return true;
    }

    private void Set(Guid runId, MultivocalRunStatus status)
    {
        var started = _status.TryGetValue(runId, out var current) ? current.StartedUtc : null;
        _status[runId] = status with { StartedUtc = started, EndedUtc = status.Running ? null : DateTime.UtcNow };
        Notify(runId);
    }

    public void SetProgress(Guid runId, string step, string line)
    {
        while (_status.TryGetValue(runId, out var current) && current.Running && current.Step == step)
        {
            if (_status.TryUpdate(runId, current with { Progress = line }, current))
            {
                Notify(runId);
                return;
            }
        }
    }

    private void Notify(Guid runId)
    {
        try { Changed?.Invoke(runId); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log.LogDebug("A listener failed: {Message}", ex.Message);
        }
    }

    private async Task RunStepsAsync(Guid runId, string? editKey)
    {
        string step = "Starting";
        try
        {
            string folder = _runs.FolderOf(runId);
            var recorder = _chat == null ? null : new RecordingChatCompletionService(ChatFor(folder), _model, keepAllAnswers: KeepAllAnswers);
            var earlier = recorder == null ? new List<LlmCallRecord>() : MultivocalRunLog.LoadCalls(folder)?.Calls ?? new List<LlmCallRecord>();
            var earlierAnswers = recorder == null ? Array.Empty<LlmAnswerRecord>() : LlmAnswerLog.TryRead(folder);
            using var recording = recorder == null ? null : LlmRecording.Begin(recorder);
            bool checkedNow = false;
            for (int guard = 0; guard < 12; guard++)
            {
                string stage = _runs.LoadHeader(runId)?.Stage ?? throw new InvalidOperationException("This run could not be found.");
                if (!HasStepsLeft(stage) || await StoppedAsync(runId)) break;
                step = StepFor(stage);
                Set(runId, new MultivocalRunStatus(true, step, null, null));
                RunStepFile.Save(folder, step, MemoryReading.Now(MultivocalProgress.KeyFor(stage)));
                string thisStep = step;
                var progress = new Progress<string>(line => SetProgress(runId, thisStep, line));
                using var label = LlmStage.Begin(MultivocalProgress.KeyFor(stage));
                bool ended = false;
                ModelKeyRefusedException? refused = null;
                try { ended = await RunStepAsync(runId, editKey, stage, progress); }
                catch (Exception ex) when (ModelKeyRefusedException.From(ex) is { } fromStep) { refused = fromStep; }
                finally { await SaveCallsAsync(folder, earlier, earlierAnswers, recorder); }
                if ((recorder?.KeyRefused ?? refused) is { } keyRefused)
                {
                    await StopForRefusedKeyAsync(runId, stage, step, keyRefused);
                    return;
                }
                if (ended) return;
                checkedNow |= stage is MultivocalWriter.StageWritten or MultivocalWriter.StageChecking;
            }
            if (checkedNow && _writer != null) await _writer.WriteMetricsAsync(runId);
            if (StatusOf(runId)?.Step != RunStages.StageCancelled) Set(runId, new MultivocalRunStatus(false, "Done", null, null));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or LlmOutputException or HttpRequestException or TaskCanceledException)
        {
            string message = ex.Message.Replace('\r', ' ').Replace('\n', ' ');
            _log.LogWarning("Multivocal run {RunId} stopped at {Step}: {Message}", runId, step, message);
            Set(runId, new MultivocalRunStatus(false, step, null, $"{step} stopped: {message}"));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log.LogError(ex, "Multivocal run {RunId} failed at {Step}", runId, step);
            Set(runId, new MultivocalRunStatus(false, step, null, $"{step} stopped because of an error on the server. Start it again to continue from this step."));
        }
    }

    private async Task<bool> RunStepAsync(Guid runId, string? editKey, string stage, IProgress<string> progress)
    {
        switch (stage)
        {
            case MultivocalPlanner.StagePlanned:
            case MultivocalSearcher.StageSearching:
                if (stage == MultivocalSearcher.StageSearching) await ResetAsync(runId, MultivocalPlanner.StagePlanned);
                await _searcher.SearchAsync(runId, editKey, progress);
                break;
            case MultivocalSearcher.StageSearched:
            case MultivocalScreener.StageScreening:
                await _screener.ScreenAsync(runId, editKey, progress);
                break;
            case MultivocalScreener.StageScreened:
            case MultivocalQualityAssessor.StageAssessing:
                await _quality.AssessAsync(runId, editKey, progress);
                break;
            case MultivocalQualityAssessor.StageAssessed:
                if (_quality.Load(runId)?.Count("Passed") is null or 0)
                {
                    Set(runId, new MultivocalRunStatus(false, "Stopped", null, "No source passed the quality check, so there is nothing to map or synthesise."));
                    return true;
                }
                await _mapper.ProposeAsync(runId, editKey);
                break;
            case MultivocalMapper.StageMapping:
                await _mapper.FixAsync(runId, editKey);
                break;
            case MultivocalMapper.StageMapped:
            case MultivocalExtractor.StageExtracting:
                await _extractor.ExtractAsync(runId, editKey, progress);
                break;
            case MultivocalExtractor.StageExtracted:
                await EnrichReferencesAsync(runId);
                await _synthesiser.SynthesiseAsync(runId, editKey, progress);
                break;
            case MultivocalSynthesiser.StageSynthesised:
            case MultivocalWriter.StageWriting:
                await SaveReferencesAsync(runId);
                if (_writer == null) { Set(runId, new MultivocalRunStatus(false, "Done", null, null)); return true; }
                await _writer.WriteAsync(runId, editKey, progress);
                break;
            case MultivocalWriter.StageWritten:
            case MultivocalWriter.StageChecking:
                if (_writer == null) { Set(runId, new MultivocalRunStatus(false, "Done", null, null)); return true; }
                await _writer.CheckAsync(runId, editKey, progress);
                break;
            default:
                throw new InvalidOperationException($"The run is at a stage the runner does not know: {stage}.");
        }
        return false;
    }

    private async Task SaveCallsAsync(string folder, IReadOnlyList<LlmCallRecord> earlier, IReadOnlyList<LlmAnswerRecord> earlierAnswers,
        RecordingChatCompletionService? recorder)
    {
        if (recorder == null || recorder.Calls.Count == 0) return;
        try
        {
            await MultivocalRunLog.WriteCallsAsync(folder, earlier, recorder.Calls, _model);
            await recorder.Answers.WriteAsync(folder, earlierAnswers);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning("The call log was not written: {Message}", ex.Message);
        }
    }

    private async Task SaveReferencesAsync(Guid runId)
    {
        var ledger = _searcher.LoadLedger(runId);
        var screening = _screener.Load(runId);
        if (ledger == null || screening == null) return;
        await GreyReferences.SaveAsync(_runs.FolderOf(runId), ledger, _pages.Load(runId), screening, _extractor.Load(runId));
    }

    private async Task ResetAsync(Guid runId, string stage)
    {
        if (_runs.LoadHeader(runId) is { } header)
            await RunHeader.WriteAsync(_runs.FolderOf(runId), header with { Stage = stage });
    }

    public static string StepFor(string stage) => stage switch
    {
        MultivocalPlanner.StagePlanned or MultivocalSearcher.StageSearching => "Searching",
        MultivocalSearcher.StageSearched or MultivocalScreener.StageScreening => "Screening",
        MultivocalScreener.StageScreened or MultivocalQualityAssessor.StageAssessing => "Scoring the quality",
        MultivocalQualityAssessor.StageAssessed => "Proposing the map",
        MultivocalMapper.StageMapping => "Fixing the map",
        MultivocalMapper.StageMapped or MultivocalExtractor.StageExtracting => "Extracting",
        MultivocalExtractor.StageExtracted => "Synthesising",
        MultivocalSynthesiser.StageSynthesised or MultivocalWriter.StageWriting => "Writing the paper",
        MultivocalWriter.StageWritten or MultivocalWriter.StageChecking => "Checking the citations",
        _ => "Done",
    };
}
