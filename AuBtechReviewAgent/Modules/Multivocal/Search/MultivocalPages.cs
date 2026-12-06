using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The page snapshots of a multivocal run (multivocal-pages.json, in the run archive) and the citation check against
// them (decision 2, the middle way). The text itself stays in the run folder (TextFolder, not in the archive) for the
// run's lifetime, so every citation check can be repeated against it; the archive gets the record only: the address
// after redirects, the access date, the SHA-256 of the text and the Wayback Machine's capture nearest to the access
// date (a lookup, not a capture this app made). The record's property names are the file's JSON names and must not
// change.
//
// Only pages the run's searches found can be fetched, so the run never fetches an address typed in or made up. Fetching
// goes through PageFetcher, which obeys robots.txt and paces each site, and needs the run's edit key. Keeping a page
// again replaces its snapshot and its text, which is named after the address. Each run has its own lock on its pages
// file, so one run never waits on another. A formal source's text is its open full text or its abstract, with its text
// basis on file (MultivocalPages.Formal.cs, decision 8); a Stack Exchange question's is the question and its answers
// from the API, with the raw answers and the authors for the licence (MultivocalPages.StackExchange.cs, #453).
//
// Invisible characters and hidden parts of the page are taken out of the text before it is kept, because a reader never
// sees them, and what was removed is on file (#369). Instruction-like phrases in the kept text are flagged for the
// reviewer with the scan version (#366); they change no decision. A paper rebuilt from an older run judges older flags
// again with the current patterns, from the kept text, so it counts only phrases aimed at the model (#478); the pages
// file is not changed.
//
// The citation check reads only the kept text, never the live page, which may have changed since the access date; a
// kept text whose SHA-256 no longer matches counts as missing. It answers "found", "not found" or "no kept page", and
// for many quotes of one run reads the pages file and each kept text once.
public sealed class PageSnapshot
{
    public string Url { get; set; } = "";

    public string FinalUrl { get; set; } = "";
    public DateTime AccessedUtc { get; set; }
    public int? Status { get; set; }
    public string ContentType { get; set; } = "";
    public string Title { get; set; } = "";

    public string TextFile { get; set; } = "";
    public string TextSha256 { get; set; } = "";
    public int Characters { get; set; }

    public string WaybackUrl { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SourceFlag>? InjectionFlags { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FlagScan { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HiddenTextRemoved? HiddenText { get; set; }

    public string? NotKept { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TextBasis { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FullTextSource { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ApiResponseFile>? ApiResponses { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ContentCredit>? Attribution { get; set; }
}

public sealed class MultivocalPagesFile
{
    public Guid RunId { get; set; }
    public List<PageSnapshot> Pages { get; set; } = new();
}

public sealed partial class MultivocalPages
{
    public const string PagesFile = "multivocal-pages.json";

    public const string TextFolder = "PageText";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> Gates = new();

    private readonly RunStore _runs;
    private readonly MultivocalSearcher _searcher;
    private readonly PageFetcher _fetcher;

    private readonly Func<AcademicPaper, string, Task<FullTextResult>>? _fullText;
    private readonly StackExchangeText _stackExchange;

    public MultivocalPages(RunStore runs, MultivocalSearcher searcher, PageFetcher fetcher, Func<AcademicPaper, string, Task<FullTextResult>>? fullText = null,
        StackExchangeText? stackExchange = null)
    {
        _stackExchange = stackExchange ?? new StackExchangeText();
        _runs = runs;
        _searcher = searcher;
        _fetcher = fetcher;
        _fullText = fullText;
    }

    public MultivocalPagesFile Load(Guid runId)
    {
        string path = Path.Join(_runs.FolderOf(runId), PagesFile);
        if (!File.Exists(path)) return new MultivocalPagesFile { RunId = runId };
        try { return JsonSerializer.Deserialize<MultivocalPagesFile>(File.ReadAllText(path), Json) ?? new MultivocalPagesFile { RunId = runId }; }
        catch (JsonException) { return new MultivocalPagesFile { RunId = runId }; }
    }

    public string? ReadText(Guid runId, PageSnapshot snapshot)
    {
        if (snapshot.TextFile.Length == 0) return null;
        string path = Path.Join(_runs.FolderOf(runId), snapshot.TextFile);
        if (!File.Exists(path)) return null;
        byte[] bytes = File.ReadAllBytes(path);
        return Sha256(bytes) == snapshot.TextSha256 ? Encoding.UTF8.GetString(bytes) : null;
    }

    public MultivocalPagesFile WithCurrentFlags(Guid runId, MultivocalPagesFile file)
    {
        foreach (var page in file.Pages.Where(p => p.InjectionFlags is { Count: > 0 } && p.FlagScan != PromptSafety.ScanVersion))
            page.InjectionFlags = PromptSafety.Current(page.InjectionFlags, page.FlagScan, page.NotKept == null ? ReadText(runId, page) : null);
        return file;
    }

    public string CheckQuote(Guid runId, string address, string quote) => QuoteChecker(runId)(address, quote);

    public Func<string, string, string> QuoteChecker(Guid runId)
    {
        var pages = Load(runId).Pages;
        var texts = new Dictionary<string, CanonicalText?>();
        return (address, quote) =>
        {
            if (!texts.TryGetValue(address, out var text))
            {
                var snapshot = pages.FirstOrDefault(p => MultivocalSearcher.AddressKey(p.Url) == address);
                string? kept = snapshot is { NotKept: null } ? ReadText(runId, snapshot) : null;
                texts[address] = text = kept == null ? null : CanonicalText.Of(kept);
            }
            if (text == null) return "no kept page";
            return CitationSupportChecker.QuoteOccursIn(quote, text) ? "found" : "not found";
        };
    }

    public async Task<PageSnapshot> KeepAsync(Guid runId, string? editKey, string url)
    {
        if (!_runs.CanEdit(runId, editKey)) throw new InvalidOperationException("Only the browser that planned this run can keep its pages.");
        var ledger = _searcher.LoadLedger(runId) ?? throw new InvalidOperationException("Search the run first.");
        string address = MultivocalSearcher.AddressKey(url);
        var found = ledger.Sources.FirstOrDefault(s => MultivocalSearcher.AddressKey(s.Record.Url) == address)
            ?? throw new InvalidOperationException("Only pages the searches found can be kept.");
        if (found.Paper is { } paper) return await KeepFormalAsync(runId, found.Record, paper);
        if (StackExchangeQuestion(found.Record) != null) return (await KeepStackExchangeAsync(runId, editKey, new[] { found.Record }))[0];

        var accessed = DateTime.UtcNow;
        var page = await _fetcher.FetchAsync(found.Record.Url);
        var snapshot = new PageSnapshot
        {
            Url = found.Record.Url,
            FinalUrl = page.FinalUrl,
            AccessedUtc = accessed,
            Status = page.Status,
            ContentType = page.ContentType,
            Title = page.Title,
            WaybackUrl = $"https://web.archive.org/web/{accessed:yyyyMMddHHmmss}/{found.Record.Url}",
            NotKept = page.NotFetched,
        };

        return await SaveAsync(runId, address, snapshot, page.NotFetched == null ? page.Text : null, page.Removed, page.HiddenText);
    }

    private async Task<PageSnapshot> SaveAsync(Guid runId, string address, PageSnapshot snapshot, string? text,
        HiddenTextRemoved? removed = null, string hidden = "")
    {
        if (text != null)
        {
            var clean = AuBtechReviewAgent.HiddenText.RemoveInvisible(text);
            text = clean.Text;
            snapshot.HiddenText = HiddenTextRemoved.Of((removed?.InvisibleCharacters ?? 0) + clean.InvisibleCharacters, removed?.HiddenElements ?? 0);
            snapshot.InjectionFlags = AuBtechReviewAgent.HiddenText.Flags(text, hidden + "\n" + clean.Hidden);
            snapshot.FlagScan = snapshot.InjectionFlags == null ? null : PromptSafety.ScanVersion;
        }

        string folder = _runs.FolderOf(runId);
        var gate = Gates.GetOrAdd(runId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            if (text != null)
            {
                byte[] bytes = new UTF8Encoding(false).GetBytes(text);
                string name = $"{TextFolder}/{Sha256(Encoding.UTF8.GetBytes(address))[..16]}.txt";
                Directory.CreateDirectory(Path.Join(folder, TextFolder));
                await File.WriteAllBytesAsync(Path.Join(folder, name), bytes);
                snapshot.TextFile = name;
                snapshot.TextSha256 = Sha256(bytes);
                snapshot.Characters = text.Length;
            }

            var file = Load(runId);
            file.Pages.RemoveAll(p => MultivocalSearcher.AddressKey(p.Url) == address);
            file.Pages.Add(snapshot);
            await SafeFile.WriteAllTextAsync(Path.Join(folder, PagesFile), JsonSerializer.Serialize(file, Json));
            return snapshot;
        }
        finally
        {
            gate.Release();
        }
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
