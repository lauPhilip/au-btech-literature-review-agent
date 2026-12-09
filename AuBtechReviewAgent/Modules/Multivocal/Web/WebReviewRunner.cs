using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// Runs a planned lean grey literature review from where it stands, without a click between the steps
// (docs/roadmap/grey-review.md, steps W-3 to W-5): search and screen, read the included pages, list each page's
// findings with checked quotes, group them into themes, then write the short report and check its citations (W-5). Which step comes next is read from the run's stage, so a
// run stopped part way continues from its step; a run left "Searching" by a restart is planned again first. A run ends
// once its report is checked ("Reported"). It runs on the server, so closing the page does not stop it. The status of a run on this server holds its
// step, last progress line and why it stopped; a second start while it runs is refused.
public sealed record WebRunStatus(bool Running, string Step, string? Progress, string? Error);

public sealed class WebReviewRunner
{
    private static ILogger _log => AppLog.For("AuBtechReviewAgent.WebReviewRunner");

    private readonly RunStore _runs;
    private readonly WebSearcher _searcher;
    private readonly WebPageReader _reader;
    private readonly WebFinder _finder;
    private readonly WebThemer _themer;
    private readonly WebReportWriter _writer;
    private readonly ConcurrentDictionary<Guid, WebRunStatus> _status = new();

    public event Action<Guid>? Changed;

    public WebReviewRunner(RunStore runs, WebSearcher searcher, WebPageReader reader, WebFinder finder, WebThemer themer, WebReportWriter writer)
    {
        _runs = runs;
        _searcher = searcher;
        _reader = reader;
        _finder = finder;
        _themer = themer;
        _writer = writer;
    }

    public WebRunStatus? StatusOf(Guid runId) => _status.TryGetValue(runId, out var status) ? status : null;

    public bool Start(Guid runId, string? editKey)
    {
        if (!_runs.CanEdit(runId, editKey) || !Claim(runId)) return false;
        _ = Task.Run(() => RunStepsAsync(runId, editKey));
        return true;
    }

    public async Task RunAsync(Guid runId, string? editKey)
    {
        if (!_runs.CanEdit(runId, editKey)) throw new InvalidOperationException("Only the browser that planned this run can run it.");
        if (!Claim(runId)) throw new InvalidOperationException("This run is running already.");
        await RunStepsAsync(runId, editKey);
    }

    public static string StepFor(string? stage) => stage switch
    {
        MultivocalPlanner.StagePlanned or WebSearcher.StageSearching => "Searching and screening",
        WebSearcher.StageScreened or WebPageReader.StageReading => "Reading the pages",
        WebPageReader.StageRead or WebFinder.StageFinding => "Listing the findings",
        WebFinder.StageFound or WebThemer.StageTheming => "Grouping the findings into themes",
        WebThemer.StageThemed or WebReportWriter.StageWriting => "Writing and checking the report",
        _ => "Done",
    };

    private bool Claim(Guid runId)
    {
        var starting = new WebRunStatus(true, "Starting", null, null);
        while (true)
        {
            if (_status.TryGetValue(runId, out var current))
            {
                if (current.Running) return false;
                if (_status.TryUpdate(runId, starting, current)) break;
            }
            else if (_status.TryAdd(runId, starting)) break;
        }
        Notify(runId);
        return true;
    }

    private async Task RunStepsAsync(Guid runId, string? editKey)
    {
        string step = "Starting";
        try
        {
            for (int guard = 0; guard < 7; guard++)
            {
                var header = _runs.LoadHeader(runId) ?? throw new InvalidOperationException("This run could not be found.");
                step = StepFor(header.Stage);
                if (step == "Done") break;
                Set(runId, new WebRunStatus(true, step, null, null));
                string thisStep = step;
                var progress = new Progress<string>(line => SetProgress(runId, thisStep, line));
                if (header.Stage == WebSearcher.StageSearching)
                    await RunHeader.WriteAsync(_runs.FolderOf(runId), header with { Stage = MultivocalPlanner.StagePlanned });
                if (header.Stage is MultivocalPlanner.StagePlanned or WebSearcher.StageSearching) await _searcher.SearchAndScreenAsync(runId, editKey, progress);
                else if (header.Stage is WebSearcher.StageScreened or WebPageReader.StageReading) await _reader.ReadAsync(runId, editKey, progress);
                else if (header.Stage is WebPageReader.StageRead or WebFinder.StageFinding) await _finder.FindAsync(runId, editKey, progress);
                else if (header.Stage is WebFinder.StageFound or WebThemer.StageTheming) await _themer.ThemeAsync(runId, editKey, progress);
                else await _writer.WriteAsync(runId, editKey, progress);
            }
            Set(runId, new WebRunStatus(false, "Done", null, null));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or LlmOutputException or HttpRequestException or TaskCanceledException)
        {
            _log.LogWarning("Web review run {RunId} stopped at {Step}: {Message}", runId, step, LogText.Sanitize(ex.Message));
            Set(runId, new WebRunStatus(false, step, null, $"{step} stopped: {LogText.Sanitize(ex.Message)}"));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log.LogError(ex, "Web review run {RunId} failed at {Step}", runId, step);
            Set(runId, new WebRunStatus(false, step, null, $"{step} stopped because of an error on the server. Start it again to continue from this step."));
        }
    }

    private void Set(Guid runId, WebRunStatus status)
    {
        _status[runId] = status;
        Notify(runId);
    }

    private void SetProgress(Guid runId, string step, string line)
    {
        while (_status.TryGetValue(runId, out var current) && current.Running && current.Step == step)
            if (_status.TryUpdate(runId, current with { Progress = line }, current))
            {
                Notify(runId);
                return;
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
}
