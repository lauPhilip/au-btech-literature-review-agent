using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// Writes a systematic run's archive from its folder, and builds its main.tex alone (without reading the source texts or
// making a zip). The archive goes to a stream, a file for a download, one file at a time (RunArchive.Write), so the
// source PDFs are never all in memory at once; it is served from a plain HTTP endpoint instead of the Blazor
// connection, whose small message size fails once real source PDFs are included. A run with no systematic review state
// gets no archive. A living run's archive is listed by its manifest's own SHA-256 (LivingVersions), so an update can
// later trust it as its parent (decision 0029). The in-memory build is kept for tests and the MCP server; it was once named GenerateManuscriptPdf,
// but it never compiled a PDF.
//
// The LaTeX interpolates decimals (pie-slice angles, axis limits), which a comma-decimal culture such as Danish wrote
// as "51,43" and broke the TikZ, so the document is always written with the invariant culture. When the saved report
// cannot be read, the archive is still built from the ledger without the report section. The reviewer's checked edits
// (report-edits.json) go into main.tex, and a run without edits is written as before; then each sentence whose citation
// the check did not confirm gets a dagger and a footnote, from the final verdicts in citation-audit.json for the text
// as it reads now. A quiet living review update has no paper, so its main.tex is the short update note (decision 0029).
public partial class PrismaReviewEngine
{
    public byte[] GenerateWorkspaceArchiveFromDisk(Guid sessionId)
    {
        using var memory = new MemoryStream();
        return WriteWorkspaceArchive(sessionId, memory) ? memory.ToArray() : Array.Empty<byte>();
    }

    public bool WriteWorkspaceArchive(Guid sessionId, Stream output)
    {
        var state = LoadState(sessionId);
        if (state == null) return false;
        var generated = GeneratedFiles(sessionId, LoadArchiveReport(sessionId), state.SynthesizedRecords, state);
        var module = ReviewModules.Find(ReviewMethod.SystematicKey)!;
        string manifestSha = RunArchive.Write(output, sessionId, GetWorkspaceFolderPath(sessionId), generated, module.ArchiveFiles,
            state.ProtocolHash, state.RunSettings?.Model);
        if (LivingProfile.IsLiving(state.Method)) LivingVersions.Register(sessionId, manifestSha);
        return true;
    }

    public string? MainTexFromDisk(Guid sessionId)
    {
        var state = LoadState(sessionId);
        if (state == null) return null;
        var mainTex = GeneratedFiles(sessionId, LoadArchiveReport(sessionId), state.SynthesizedRecords, state).First(f => f.Path == "main.tex");
        return new UTF8Encoding(false).GetString(mainTex.Content);
    }

    public byte[] GenerateWorkspaceArchive(Guid sessionId, PrismaReport report, List<IncludedPaperMetricRow> records, ReviewState? state = null)
    {
        var generated = GeneratedFiles(sessionId, report, records, state);
        var module = ReviewModules.Find(ReviewMethod.SystematicKey)!;
        return RunArchive.Build(sessionId, GetWorkspaceFolderPath(sessionId), generated, module.ArchiveFiles,
            state?.ProtocolHash, state?.RunSettings?.Model);
    }

    private List<(string Path, byte[] Content)> GeneratedFiles(Guid sessionId, PrismaReport report, List<IncludedPaperMetricRow> records, ReviewState? state)
    {
        var previousCulture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try { return state?.LivingUpdate?.Quiet == true ? QuietNoteFiles(sessionId, state) : BuildGeneratedFiles(sessionId, report, records, state); }
        finally { System.Globalization.CultureInfo.CurrentCulture = previousCulture; }
    }

    private PrismaReport LoadArchiveReport(Guid sessionId)
    {
        var report = new PrismaReport();
        string reportPath = GetReportFilePath(sessionId);
        if (File.Exists(reportPath))
        {
            try
            {
                string content = File.ReadAllText(reportPath);
                report = JsonSerializer.Deserialize<PrismaReport>(content, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new PrismaReport();
            }
            catch (Exception ex)
            {
                _log.LogWarning("Archive: could not read prisma-report.json: {Message}", LogText.Sanitize(ex.Message));
            }
        }

        var edits = LoadReportEdits(sessionId);
        return CitationMarkers.MarkUnconfirmed(ReportEdits.Apply(report, edits), ReportEdits.Checks(LoadSupportChecks(sessionId), edits));
    }

    private List<CitationSupportResult> LoadSupportChecks(Guid sessionId)
    {
        string path = Path.Join(GetWorkspaceFolderPath(sessionId), "citation-audit.json");
        if (!File.Exists(path)) return new();
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.TryGetProperty("SupportChecks", out var checks)
                ? JsonSerializer.Deserialize<List<CitationSupportResult>>(checks.GetRawText()) ?? new()
                : new();
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _log.LogWarning("Archive: could not read citation-audit.json: {Message}", LogText.Sanitize(ex.Message));
            return new();
        }
    }
}
