using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using Microsoft.Extensions.Logging;
using UglyToad.PdfPig;

namespace AuBtechReviewAgent;

// Finding a legal full text for an included paper, downloading it and splitting it into page-tagged chunks for the
// ledger. Tried in order: arXiv; the open-access PDF link the source reported (OpenAlex, Semantic Scholar, Crossref);
// Zenodo's own API for a Zenodo DOI (Unpaywall does not cover them, and only a public PDF of an open record is used);
// Unpaywall by DOI. No chunks, with the reason, when none is available. PDFs over 40 MB are not downloaded. The PDF is
// named by FullTextFile (#587); an older run's copy under its title is read, never written. Chunks carry the last path
// segment of the paper id and hold only the text a reader sees: hidden runs of letters are taken out and counted (#534).
// A cancelled run stops the downloads and the reading (#588).
public record DocumentChunk(string SourceId, int PageNumber, string Text);

public record FullTextResult(IReadOnlyList<DocumentChunk> Chunks, string Source, string? Url)
{
    public int HiddenParts { get; init; }

    public string Hidden { get; init; } = "";
}

public static partial class FullTextDownloader
{
    public const long MaxPdfBytes = 40L * 1024 * 1024;

    private static readonly ILogger _log = AppLog.For("FullTextDownloader");

    public static async Task<FullTextResult> IngestAndChunkPaperAsync(AcademicPaper paper, string targetDir, string contactEmail = "",
        CancellationToken cancel = default)
    {
        if (string.IsNullOrWhiteSpace(targetDir)) return new FullTextResult(Array.Empty<DocumentChunk>(), "none", null);
        Directory.CreateDirectory(targetDir);

        string pdfPath = Path.Join(targetDir, FullTextFile.PdfName(paper));
        string legacyPath = Path.Join(targetDir, PdfFileName(paper.Title));
        if (!File.Exists(pdfPath) && File.Exists(legacyPath)) pdfPath = legacyPath;
        string sourceId = ChunkSourceId(paper.Id);

        var candidates = new List<(string Label, string Url)>();
        if (paper.Id.Contains("arxiv.org", StringComparison.OrdinalIgnoreCase))
            candidates.Add(("arXiv", $"https://arxiv.org/pdf/{sourceId}.pdf"));
        else if ((paper.Doi ?? "").StartsWith("10.48550/arxiv.", StringComparison.OrdinalIgnoreCase))
            candidates.Add(("arXiv", $"https://arxiv.org/pdf/{paper.Doi!.Substring("10.48550/arxiv.".Length)}.pdf"));
        if (!string.IsNullOrWhiteSpace(paper.PdfUrl)) candidates.Add(("open-access link from the source", paper.PdfUrl!));
        string? zenodoRecord = ZenodoRecordId(paper.Doi);

        string label = "none";
        string? usedUrl = null;
        if (!File.Exists(pdfPath))
        {
            foreach (var (candidateLabel, url) in candidates)
            {
                if (await TryDownloadPdfAsync(url, pdfPath, cancel: cancel)) { label = candidateLabel; usedUrl = url; break; }
            }
            cancel.ThrowIfCancellationRequested();
            if (usedUrl == null && zenodoRecord != null)
            {
                string? zenodoUrl = await FindZenodoPdfAsync(zenodoRecord);
                if (zenodoUrl != null && await TryDownloadPdfAsync(zenodoUrl, pdfPath, cancel: cancel)) { label = "Zenodo"; usedUrl = zenodoUrl; }
            }
            cancel.ThrowIfCancellationRequested();
            if (usedUrl == null && !string.IsNullOrWhiteSpace(paper.Doi) && !string.IsNullOrWhiteSpace(contactEmail) && UnpaywallKnows(paper.Doi!))
            {
                string? answer = await AskUnpaywallAsync(paper.Doi!, contactEmail);
                string? oaUrl = answer == null ? null : ParseUnpaywallPdfUrl(answer);
                if (oaUrl != null && await TryDownloadPdfAsync(oaUrl, pdfPath, cancel: cancel))
                {
                    label = "Unpaywall";
                    usedUrl = oaUrl;
                    SaveUnpaywallAnswer(targetDir, paper.Doi!, answer!);
                }
            }
        }
        else
        {
            label = "already downloaded";
        }
        if (usedUrl != null) FullTextFile.WriteRecord(targetDir, paper, usedUrl);

        if (!File.Exists(pdfPath)) return new FullTextResult(Array.Empty<DocumentChunk>(), candidates.Count == 0 && string.IsNullOrWhiteSpace(contactEmail) ? "none (no open-access copy known)" : "none (no legal open-access PDF found)", null);
        var pdf = ReadPdf(pdfPath, sourceId, cancel);
        return new FullTextResult(pdf.Chunks, label, usedUrl) { HiddenParts = pdf.HiddenParts, Hidden = pdf.Hidden };
    }

    public static string ChunkSourceId(string paperId)
    {
        string token = paperId.Contains('/') ? paperId.Split('/').Last() : paperId;
        return Regex.Replace(token, @"[^a-zA-Z0-9\.\-]", "_");
    }

    public static string? ZenodoRecordId(string? doi)
    {
        if (string.IsNullOrWhiteSpace(doi)) return null;
        var match = Regex.Match(doi.Trim(), @"^10\.5281/zenodo\.(\d+)$", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        return match.Success ? match.Groups[1].Value : null;
    }

    public static async Task<string?> FindZenodoPdfAsync(string recordId)
    {
        try
        {
            string json = await OpenSourceHttp.GetStringAsync($"https://zenodo.org/api/records/{Uri.EscapeDataString(recordId)}");
            return ParseZenodoPdfUrl(json);
        }
        catch (Exception ex)
        {
            _log.LogInformation("Zenodo lookup for record {Record} failed: {Message}", recordId, ex.Message);
            return null;
        }
    }

    public static string? ParseZenodoPdfUrl(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("metadata", out var meta) && meta.TryGetProperty("access_right", out var access)
            && access.ValueKind == JsonValueKind.String && !string.Equals(access.GetString(), "open", StringComparison.OrdinalIgnoreCase))
            return null;
        if (!root.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array) return null;
        foreach (var file in files.EnumerateArray())
        {
            string key = file.TryGetProperty("key", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() ?? "" : "";
            if (!key.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) continue;
            if (file.TryGetProperty("links", out var links) && links.TryGetProperty("self", out var self) && self.ValueKind == JsonValueKind.String)
                return self.GetString();
        }
        return null;
    }

    public static (List<DocumentChunk> Chunks, int HiddenParts, string Hidden) ReadPdf(string pdfPath, string sourceId, CancellationToken cancel = default)
    {
        var chunks = new List<DocumentChunk>();
        var hidden = new StringBuilder();
        int parts = 0;
        try
        {
            using PdfDocument document = PdfDocument.Open(pdfPath);
            foreach (var (number, visible) in PdfVisibleText.Pages(document))
            {
                cancel.ThrowIfCancellationRequested();
                parts += visible.HiddenParts;
                if (visible.Hidden.Length > 0) hidden.Append(visible.Hidden).Append('\n');
                string pageText = Regex.Replace(visible.Text.Trim(), @"\s+", " ");
                if (string.IsNullOrWhiteSpace(pageText)) continue;

                const int chunkSize = 600, overlap = 100;
                for (int i = 0; i < pageText.Length; i += chunkSize - overlap)
                {
                    if (i + chunkSize > pageText.Length)
                    {
                        string finalSegment = pageText.Substring(i).Trim();
                        if (finalSegment.Length > 50) chunks.Add(new DocumentChunk(sourceId, number, finalSegment));
                        break;
                    }
                    chunks.Add(new DocumentChunk(sourceId, number, pageText.Substring(i, chunkSize).Trim()));
                }
            }
        }
        catch (Exception ex) when (!cancel.IsCancellationRequested)
        {
            _log.LogInformation("Could not read PDF {File}: {Message}", Path.GetFileName(pdfPath), ex.Message);
        }
        return (chunks, parts, hidden.ToString());
    }
}
