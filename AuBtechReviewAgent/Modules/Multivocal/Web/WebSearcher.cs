using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The search and screening step of a lean grey literature review (docs/roadmap/grey-review.md, step W-3), in one step
// because Tavily's terms forbid keeping its titles and snippets: they live in memory only while each hit is screened.
// Each planned string is sent once to Tavily with the plan's hits, dates and sites (one credit each). The note written
// in code in place of each raw answer goes to SourceResponses/ with its SHA-256. Hits are merged by address
// (MultivocalSearcher.AddressKey); each new hit is screened once against the question (WebScreener), a few at a time.
// One failing search does not stop the others, and the file says what failed. The run goes from "Planned" through
// "Searching" to "Screened" and needs the run's edit key; if the step fails, the run is planned again, so starting it
// again sends the searches again. With no Tavily key on the server the step is refused before any search.
public sealed class WebSearcher
{
    public const string SearchFile = "web-search.json";
    public const string StageSearching = "Searching";
    public const string StageScreened = "Screened";
    public const int Parallel = 4;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly RunStore _runs;
    private readonly WebReviewPlanner _planner;
    private readonly Func<WebSearchFilter, IGreySource?> _search;
    private readonly Func<IChatCompletionService> _chat;
    private readonly string _model;

    public WebSearcher(RunStore runs, WebReviewPlanner planner, Func<WebSearchFilter, IGreySource?> search, Func<IChatCompletionService> chat, string model = "")
    {
        _runs = runs;
        _planner = planner;
        _search = search;
        _chat = chat;
        _model = model;
    }

    public WebSearchFile? Load(Guid runId)
    {
        string path = Path.Join(_runs.FolderOf(runId), SearchFile);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<WebSearchFile>(File.ReadAllText(path), Json); }
        catch (JsonException) { return null; }
    }

    public async Task<WebSearchFile> SearchAndScreenAsync(Guid runId, string? editKey, IProgress<string>? progress = null)
    {
        if (!_runs.CanEdit(runId, editKey)) throw new InvalidOperationException("Only the browser that planned this run can start its search.");
        var planned = _planner.Load(runId) ?? throw new InvalidOperationException("This run has no web review plan.");
        var header = _runs.LoadHeader(runId) ?? throw new InvalidOperationException("This run could not be found.");
        if (header.Stage != MultivocalPlanner.StagePlanned) throw new InvalidOperationException("This run has been searched already.");
        var source = _search(planned.Plan.Filter) ?? throw new InvalidOperationException("No Tavily key is set on this server, so the web cannot be searched.");
        string folder = _runs.FolderOf(runId);
        await RunHeader.WriteAsync(folder, header with { Stage = StageSearching });
        try
        {
            var file = new WebSearchFile { RunId = runId, SearchedUtc = DateTime.UtcNow, ScreeningModel = _model };
            var records = await SearchAsync(folder, planned.Plan, source, file, progress);
            await ScreenAsync(planned.Plan.Question, file, records, progress);
            await SafeFile.WriteAllTextAsync(Path.Join(folder, SearchFile), JsonSerializer.Serialize(file, Json));
            await RunHeader.WriteAsync(folder, header with { Stage = StageScreened });
            return file;
        }
        catch
        {
            await RunHeader.WriteAsync(folder, header with { Stage = MultivocalPlanner.StagePlanned });
            throw;
        }
    }

    private static async Task<Dictionary<string, GreyRecord>> SearchAsync(string folder, WebReviewPlan plan, IGreySource source, WebSearchFile file, IProgress<string>? progress)
    {
        var records = new Dictionary<string, GreyRecord>(StringComparer.OrdinalIgnoreCase);
        string raw = Path.Join(folder, RunArchive.RawResponsesFolder);
        Directory.CreateDirectory(raw);
        for (int i = 0; i < plan.SearchStrings.Count; i++)
        {
            string text = plan.SearchStrings[i];
            progress?.Report($"Search {i + 1} of {plan.SearchStrings.Count}: \"{text}\"");
            var log = new WebSearchLog { Number = i + 1, SearchString = text, SearchedUtc = DateTime.UtcNow };
            file.Searches.Add(log);
            try
            {
                var found = await source.SearchAsync(text, plan.Results);
                file.Credits++;
                log.Returned = found.Count;
                foreach (var note in source.LastRawResponses.Take(1))
                {
                    byte[] bytes = new UTF8Encoding(false).GetBytes(note);
                    string name = $"web-tavily-{i + 1}.json";
                    await File.WriteAllBytesAsync(Path.Join(raw, name), bytes);
                    log.NoteFile = $"{RunArchive.RawResponsesFolder}/{name}";
                    log.NoteSha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
                }
                foreach (var record in found)
                {
                    string address = MultivocalSearcher.AddressKey(record.Url);
                    if (file.Hits.FirstOrDefault(h => MultivocalSearcher.AddressKey(h.Url) == address) is { } known)
                    {
                        if (!known.FoundBy.Contains(i + 1)) known.FoundBy.Add(i + 1);
                        continue;
                    }
                    file.Hits.Add(new WebHit { Url = record.Url, Kind = TavilySource.KindOf(record.Url), FoundBy = { i + 1 } });
                    records[address] = record;
                    log.New++;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                log.Error = $"{ex.GetType().Name}: {LogText.Sanitize(ex.Message)}";
            }
        }
        return records;
    }

    private async Task ScreenAsync(string question, WebSearchFile file, Dictionary<string, GreyRecord> records, IProgress<string>? progress)
    {
        using var gate = new SemaphoreSlim(Parallel);
        int done = 0;
        await Task.WhenAll(file.Hits.Select(async hit =>
        {
            await gate.WaitAsync();
            try
            {
                var record = records[MultivocalSearcher.AddressKey(hit.Url)];
                (hit.Decision, hit.Reason) = await WebScreener.ScreenAsync(_chat(), question, record);
                progress?.Report($"Screened {Interlocked.Increment(ref done)} of {file.Hits.Count} hits");
            }
            finally
            {
                gate.Release();
            }
        }));
    }
}
