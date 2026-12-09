using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The reading step of a lean grey literature review (docs/roadmap/grey-review.md, step W-3): every page that screening
// included is fetched politely by the module's page fetcher (robots.txt first, each site paced) and its readable text
// is kept as the run's own snapshot in PageText/, with its SHA-256, its length and when it was read. A page that cannot
// be read keeps the fetcher's reason. Invisible characters are taken out and instruction-like text is flagged on the
// snapshot, as for every grey page; later steps pass the text to the model as data. The snapshots are written to
// web-pages.json in the order of the hits. The title is the page's own, never the search engine's. No quality score is
// given (decision 0026). The run goes from "Screened" through "Reading" to "Read" and needs the run's edit key; a step
// that fails is screened again, and pages read before are read again.
public sealed class WebPagesFile
{
    public Guid RunId { get; set; }
    public List<PageSnapshot> Pages { get; set; } = new();
}

public sealed class WebPageReader
{
    public const string PagesFile = "web-pages.json";
    public const string StageReading = "Reading";
    public const string StageRead = "Read";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly RunStore _runs;
    private readonly WebSearcher _searcher;
    private readonly PageFetcher _fetcher;

    public WebPageReader(RunStore runs, WebSearcher searcher, PageFetcher fetcher)
    {
        _runs = runs;
        _searcher = searcher;
        _fetcher = fetcher;
    }

    public WebPagesFile? Load(Guid runId)
    {
        string path = Path.Join(_runs.FolderOf(runId), PagesFile);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<WebPagesFile>(File.ReadAllText(path), Json); }
        catch (JsonException) { return null; }
    }

    public async Task<WebPagesFile> ReadAsync(Guid runId, string? editKey, IProgress<string>? progress = null)
    {
        if (!_runs.CanEdit(runId, editKey)) throw new InvalidOperationException("Only the browser that planned this run can read its pages.");
        var header = _runs.LoadHeader(runId) ?? throw new InvalidOperationException("This run could not be found.");
        if (header.Stage is not (WebSearcher.StageScreened or StageReading)) throw new InvalidOperationException("This run is not ready to read its pages.");
        var search = _searcher.Load(runId) ?? throw new InvalidOperationException("This run has no search on file.");
        string folder = _runs.FolderOf(runId);
        await RunHeader.WriteAsync(folder, header with { Stage = StageReading });
        try
        {
            var file = new WebPagesFile { RunId = runId };
            var included = search.Hits.Where(h => h.Decision == WebHit.Included).ToList();
            for (int i = 0; i < included.Count; i++)
            {
                progress?.Report($"Reading page {i + 1} of {included.Count}");
                file.Pages.Add(await SnapshotAsync(folder, included[i].Url));
            }
            await SafeFile.WriteAllTextAsync(Path.Join(folder, PagesFile), JsonSerializer.Serialize(file, Json));
            await RunHeader.WriteAsync(folder, header with { Stage = StageRead });
            return file;
        }
        catch
        {
            await RunHeader.WriteAsync(folder, header with { Stage = WebSearcher.StageScreened });
            throw;
        }
    }

    private async Task<PageSnapshot> SnapshotAsync(string folder, string url)
    {
        var accessed = DateTime.UtcNow;
        var page = await _fetcher.FetchAsync(url);
        var snapshot = new PageSnapshot
        {
            Url = url,
            FinalUrl = page.FinalUrl,
            AccessedUtc = accessed,
            Status = page.Status,
            ContentType = page.ContentType,
            Title = page.Title,
            WaybackUrl = $"https://web.archive.org/web/{accessed:yyyyMMddHHmmss}/{url}",
            NotKept = page.NotFetched ?? (string.IsNullOrWhiteSpace(page.Text) ? "the page has no readable text" : null),
        };
        if (snapshot.NotKept != null) return snapshot;

        var clean = HiddenText.RemoveInvisible(page.Text);
        snapshot.HiddenText = HiddenTextRemoved.Of((page.Removed?.InvisibleCharacters ?? 0) + clean.InvisibleCharacters, page.Removed?.HiddenElements ?? 0);
        snapshot.InjectionFlags = HiddenText.Flags(clean.Text, page.HiddenText + "\n" + clean.Hidden);
        snapshot.FlagScan = snapshot.InjectionFlags == null ? null : PromptSafety.ScanVersion;
        byte[] bytes = new UTF8Encoding(false).GetBytes(clean.Text);
        string name = $"{MultivocalPages.TextFolder}/{Sha256(Encoding.UTF8.GetBytes(MultivocalSearcher.AddressKey(url)))[..16]}.txt";
        Directory.CreateDirectory(Path.Join(folder, MultivocalPages.TextFolder));
        await File.WriteAllBytesAsync(Path.Join(folder, name), bytes);
        snapshot.TextFile = name;
        snapshot.TextSha256 = Sha256(bytes);
        snapshot.Characters = clean.Text.Length;
        return snapshot;
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
