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

// The findings step of a lean grey literature review (docs/roadmap/grey-review.md, step W-4, decision 0026): for each
// page that was read, the model lists what the page says about the question, each finding with a verbatim quote. The
// snapshot is read again only when its SHA-256 still matches web-pages.json. A page up to WholeUpTo characters is sent
// whole; a longer one as its first passages and the passages that share the most words with the question
// (PassageSelection), each copied from the snapshot, and web-findings.json says which part was sent. The page and the
// question go to the model as data (PromptSafety.Wrap). The answer is JSON checked in code (at most MaxPerPage findings,
// each one sentence of at most MaxFinding characters with no phrase aimed at the model, and a quote; a page about
// prompts names "the system prompt" honestly, so only a strong PromptSafety hit is refused); a finding whose quote
// is not found in what was sent is not kept but listed as rejected with the reason, and so is one that repeats a kept
// finding's quote. A page whose model call fails keeps the reason, and the other pages go on. Kept findings are numbered
// F1, F2 and so on in page order. The run goes from "Read" through "Finding" to "Found" and back to "Read" on failure.
// Raise PromptVersion when the prompt changes.
public sealed class WebFinder
{
    public const string FindingsFile = "web-findings.json";
    public const string StageFinding = "Finding";
    public const string StageFound = "Found";
    public const string PromptVersion = "web-findings-v1";
    public const int MaxPerPage = 5;
    public const int MaxFinding = 300;
    public const int WholeUpTo = 8_000;
    public const int LeadPassages = 2;
    public const int RelevantPassages = 12;
    public const int Parallel = 4;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly RunStore _runs;
    private readonly WebReviewPlanner _planner;
    private readonly WebPageReader _reader;
    private readonly Func<IChatCompletionService> _chat;
    private readonly string _model;

    public WebFinder(RunStore runs, WebReviewPlanner planner, WebPageReader reader, Func<IChatCompletionService> chat, string model = "")
    {
        _runs = runs;
        _planner = planner;
        _reader = reader;
        _chat = chat;
        _model = model;
    }

    public sealed class Answer
    {
        public List<Item> Findings { get; set; } = new();
    }

    public sealed class Item
    {
        public string? Finding { get; set; }
        public string? Quote { get; set; }
    }

    public WebFindingsFile? Load(Guid runId)
    {
        string path = Path.Join(_runs.FolderOf(runId), FindingsFile);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<WebFindingsFile>(File.ReadAllText(path), Json); }
        catch (JsonException) { return null; }
    }

    public async Task<WebFindingsFile> FindAsync(Guid runId, string? editKey, IProgress<string>? progress = null)
    {
        if (!_runs.CanEdit(runId, editKey)) throw new InvalidOperationException("Only the browser that planned this run can list its findings.");
        var planned = _planner.Load(runId) ?? throw new InvalidOperationException("This run has no web review plan.");
        var header = _runs.LoadHeader(runId) ?? throw new InvalidOperationException("This run could not be found.");
        if (header.Stage is not (WebPageReader.StageRead or StageFinding)) throw new InvalidOperationException("This run is not ready for its findings.");
        var pages = _reader.Load(runId) ?? throw new InvalidOperationException("This run has no pages on file.");
        string folder = _runs.FolderOf(runId);
        await RunHeader.WriteAsync(folder, header with { Stage = StageFinding });
        try
        {
            var read = pages.Pages.Where(p => p.NotKept == null).ToList();
            using var gate = new SemaphoreSlim(Parallel);
            int done = 0;
            var results = await Task.WhenAll(read.Select(async page =>
            {
                await gate.WaitAsync();
                try { return await FindOneAsync(folder, planned.Plan.Question, page); }
                finally
                {
                    gate.Release();
                    progress?.Report($"Findings listed for {Interlocked.Increment(ref done)} of {read.Count} pages");
                }
            }));
            var file = new WebFindingsFile { RunId = runId, FoundUtc = DateTime.UtcNow, Model = _model, Pages = results.ToList() };
            Number(file);
            await SafeFile.WriteAllTextAsync(Path.Join(folder, FindingsFile), JsonSerializer.Serialize(file, Json));
            await RunHeader.WriteAsync(folder, header with { Stage = StageFound });
            return file;
        }
        catch
        {
            await RunHeader.WriteAsync(folder, header with { Stage = WebPageReader.StageRead });
            throw;
        }
    }

    public static TextForModel TextFor(string text, string question)
    {
        if (text.Length <= WholeUpTo) return new TextForModel(text, null);
        var passages = PassageSelection.Lines(text);
        if (passages.Count <= LeadPassages + RelevantPassages) return new TextForModel(text, null);
        var chosen = passages.Take(LeadPassages)
            .Concat(PassageSelection.MostRelevant(text, passages.Skip(LeadPassages).ToList(), TextRelevance.Terms(question), RelevantPassages));
        return PassageSelection.Join(text, chosen, passages.Count, GreyPageText.Of);
    }

    public static string Prompt(string question, string url, string sent, bool passages) => $$"""
        You read one web page for a review of what the web says about one question. List what this page says that helps answer the question.

        {{PromptSafety.DataOnlyNotice}}

        THE QUESTION:
        {{PromptSafety.Wrap(question, "the reviewer's question")}}

        THE PAGE ({{url}}){{(passages ? ", as passages chosen from it; [passage break] marks a gap" : "")}}:
        {{PromptSafety.Wrap(sent, "a web page")}}

        Give at most {{MaxPerPage}} findings. Each finding is one sentence in your own words that states what the page says, not what you know. Each finding needs a quote: words copied exactly from the page, one or two sentences, that show the finding is on the page. Do not join words from different places into one quote. If the page says nothing that helps answer the question, give no findings.

        Respond ONLY with a valid minified JSON object: {"findings":[{"finding":"one sentence","quote":"exact words from the page"}]}
        """;

    public static string? Problem(Answer answer)
    {
        if (answer.Findings.Count > MaxPerPage) return $"give at most {MaxPerPage} findings.";
        foreach (var item in answer.Findings)
        {
            string text = item.Finding?.Trim() ?? "";
            if (text.Length == 0 || text.Length > MaxFinding) return $"every finding must be one sentence of at most {MaxFinding} characters.";
            if (PromptSafety.AnyStrong(PromptSafety.Find(text))) return "a finding must only say what the page says about the question.";
            if (string.IsNullOrWhiteSpace(item.Quote)) return "every finding needs a quote copied from the page.";
        }
        return null;
    }

    public static WebPageFindings Check(WebPageFindings page, Answer answer, string sent)
    {
        var spans = PassageSelection.Spans(sent);
        foreach (var item in answer.Findings)
        {
            string text = ReviewInputGuard.Normalize(item.Finding, singleLine: true).Trim();
            string quote = ReviewInputGuard.Normalize(item.Quote, singleLine: true).Trim();
            string? reason = !PassageSelection.QuoteFound(quote, spans) ? "The quote was not found in the page."
                : page.Findings.Any(f => f.Quote.Equals(quote, StringComparison.OrdinalIgnoreCase)) ? "The quote repeats another finding's quote."
                : null;
            if (reason == null) page.Findings.Add(new WebFinding { Text = text, Quote = quote });
            else page.Rejected.Add(new WebRejectedFinding { Text = text, Quote = quote, Reason = reason });
        }
        return page;
    }

    public static void Number(WebFindingsFile file)
    {
        int n = 0;
        foreach (var finding in file.All) finding.Id = $"F{++n}";
    }

    private async Task<WebPageFindings> FindOneAsync(string folder, string question, PageSnapshot snapshot)
    {
        var result = new WebPageFindings { Url = snapshot.Url, TextSha256 = snapshot.TextSha256 };
        string? text = ReadText(folder, snapshot);
        if (text == null)
        {
            result.Error = "The page's snapshot is missing or no longer matches its SHA-256.";
            return result;
        }
        var sent = TextFor(text, question);
        result.Passages = sent.Passages;
        try
        {
            Answer answer;
            using (LlmStage.Begin("extraction"))
                answer = await LlmJson.GetAsync<Answer>(_chat(), Prompt(question, snapshot.Url, sent.Text, sent.Passages != null), LlmJson.JsonMode(0), Problem);
            return Check(result, answer, sent.Text);
        }
        catch (Exception ex) when (ex is LlmOutputException or HttpRequestException or TaskCanceledException)
        {
            result.Error = $"The model's answer could not be used: {LogText.Sanitize(ex.Message)}";
            return result;
        }
    }

    private static string? ReadText(string folder, PageSnapshot snapshot)
    {
        if (snapshot.TextFile.Length == 0) return null;
        string path = Path.Join(folder, snapshot.TextFile);
        if (!File.Exists(path)) return null;
        byte[] bytes = File.ReadAllBytes(path);
        return Convert.ToHexString(SHA256.HashData(bytes)).Equals(snapshot.TextSha256, StringComparison.OrdinalIgnoreCase) ? Encoding.UTF8.GetString(bytes) : null;
    }
}
