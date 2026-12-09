using System;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace AuBtechReviewAgent;

// The run downloads under /api/workspace/{id}/: the archive, the references (included papers, or a multivocal run's grey
// sources, as BibTeX or RIS), every screened record as RIS tagged "included" or "excluded: reason", the ledger, the
// protocol, a multivocal run's main.tex and its report. A web review's references are the files its report step wrote
// in code (WebReportWriter), served only for a run that has its report. They are real HTTP downloads, not sent through the Blazor
// connection, whose small message size fails once a run holds real source PDFs. The archive is written to a file in the
// run folder one source file at a time and sent from there (#306, audit C4), and a finished run's archive is kept
// (RunArchiveCache). The ledger is the systematic run's record of every step, decision and reason, the same file as in
// the archive and the paper's "Decision log" button; it is opened with FileShare.ReadWrite so a download never fails
// while the run saves it (the file is replaced whole), and a multivocal run has none, so 404. The protocol (PRISMA item
// 24) is shown, not saved. main.tex (MLR G-8) and the multivocal report (MLR block G) are built in code from the run's
// files. Each answer carries Last-Modified and an ETag from the run folder's RunFolderStamp: If-None-Match decides when
// sent, else If-Modified-Since (RFC 9110, section 13.2.2), checked before anything is built, so a repeat download of an
// unchanged run is a 304 that costs only the stamp (issue #306); a missing run or file is 404. The handlers use the
// services passed in here instead of taking them as handler parameters: every handler parameter counts as request
// input for static analysis, and the services are not.
public static class WorkspaceDownloads
{
    public static void MapWorkspaceDownloads(this WebApplication app, PrismaReviewEngine engine, MultivocalWriter writer, MultivocalReporter reporter)
    {
        var runs = engine.Store;

        app.MapGet("/api/workspace/{sessionId:guid}/archive", (Guid sessionId, HttpContext http) =>
        {
            string folder = runs.FolderOf(sessionId);
            var stamp = RunFolderStamp.Of(folder);
            if (stamp == null) return Results.NotFound();
            if (IsNotModified(http.Request, stamp)) return NotModified(http.Response, stamp);

            var header = runs.LoadHeader(sessionId);
            bool multivocal = header?.Module == "multivocal";
            var zip = RunArchiveCache.GetOrBuild(folder, stamp, RunArchiveCache.IsFinished(header, runs.IsActive(sessionId)), output =>
            {
                multivocal = false;
                if (engine.WriteWorkspaceArchive(sessionId, output)) return true;
                multivocal = writer.WriteArchive(sessionId, output);
                return multivocal;
            });
            if (zip == null) return Results.NotFound();
            string fileName = multivocal ? $"MLR_Run_Archive_{DateTime.UtcNow:yyyyMMdd}.zip" : $"PRISMA_Evaluation_Footprint_{DateTime.UtcNow:yyyyMMdd}.zip";
            return Results.File(zip, contentType: "application/zip", fileDownloadName: fileName,
                lastModified: stamp.LastModified, entityTag: new EntityTagHeaderValue(stamp.ETag));
        }).RequireRateLimiting("ArchiveDownloadPolicy");

        app.MapGet("/api/workspace/{sessionId:guid}/references.{format}", (Guid sessionId, string format, HttpContext http) =>
        {
            if (format is not ("bib" or "ris")) return Results.NotFound();
            string mime = format == "bib" ? "application/x-bibtex" : "application/x-research-info-systems";
            return Serve(runs, http, sessionId, () => Utf8(engine.ExportReferences(sessionId, format) ?? reporter.ExportReferences(sessionId, format) ?? WebReferences(runs, sessionId, $"references.{format}")),
                mime, $"references.{format}");
        }).RequireRateLimiting("ArchiveDownloadPolicy");

        app.MapGet("/api/workspace/{sessionId:guid}/screened.ris", (Guid sessionId, HttpContext http) =>
            Serve(runs, http, sessionId, () => Utf8(engine.ExportReferences(sessionId, "screened") ?? reporter.ExportReferences(sessionId, "screened")),
                "application/x-research-info-systems", "screened.ris"))
            .RequireRateLimiting("ArchiveDownloadPolicy");

        app.MapGet("/api/workspace/{sessionId:guid}/" + LedgerDownload, (Guid sessionId, HttpContext http) =>
            Serve(runs, http, sessionId, () => LedgerBytes(runs, sessionId), "application/json; charset=utf-8", LedgerDownload))
            .RequireRateLimiting("ArchiveDownloadPolicy");

        app.MapGet("/api/workspace/{sessionId:guid}/protocol.md", (Guid sessionId, HttpContext http) =>
            Serve(runs, http, sessionId, () => Utf8(engine.Store.ReadProtocol(sessionId)), "text/markdown; charset=utf-8", null))
            .RequireRateLimiting("ArchiveDownloadPolicy");

        app.MapGet("/api/workspace/{sessionId:guid}/main.tex", (Guid sessionId, HttpContext http) =>
            Serve(runs, http, sessionId, () => Utf8(writer.MainTex(sessionId)), "application/x-tex; charset=utf-8", MultivocalPaper.MainTexFile))
            .RequireRateLimiting("ArchiveDownloadPolicy");

        app.MapGet("/api/workspace/{sessionId:guid}/mlr-report.md", (Guid sessionId, HttpContext http) =>
            Serve(runs, http, sessionId, () => Utf8(reporter.Build(sessionId)?.ToMarkdown()), "text/markdown; charset=utf-8", MultivocalReporter.ReportFile))
            .RequireRateLimiting("ArchiveDownloadPolicy");
    }

    public const string LedgerDownload = "ledger.json";

    public static byte[]? LedgerBytes(RunStore runs, Guid runId)
    {
        string path = Path.Join(runs.FolderOf(runId), GallerySnapshot.LedgerFile);
        if (!File.Exists(path)) return null;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    public static string? WebReferences(RunStore runs, Guid runId, string name)
    {
        string folder = runs.FolderOf(runId);
        string path = Path.Join(folder, name);
        return File.Exists(Path.Join(folder, WebReportWriter.ReportFile)) && File.Exists(path) ? File.ReadAllText(path) : null;
    }

    private static byte[]? Utf8(string? text) => text == null ? null : new UTF8Encoding(false).GetBytes(text);

    public static IResult Serve(RunStore runs, HttpContext http, Guid runId, Func<byte[]?> build, string contentType, string? fileName)
    {
        var stamp = RunFolderStamp.Of(runs.FolderOf(runId));
        if (stamp == null) return Results.NotFound();
        if (IsNotModified(http.Request, stamp)) return NotModified(http.Response, stamp);
        byte[]? content = build();
        return content == null ? Results.NotFound()
            : Results.File(content, contentType: contentType, fileDownloadName: fileName,
                lastModified: stamp.LastModified, entityTag: new EntityTagHeaderValue(stamp.ETag));
    }

    public static bool IsNotModified(HttpRequest request, RunFolderStamp stamp)
    {
        var headers = request.GetTypedHeaders();
        if (headers.IfNoneMatch is { Count: > 0 } tags)
        {
            var current = new EntityTagHeaderValue(stamp.ETag);
            return tags.Any(t => t.Equals(EntityTagHeaderValue.Any) || t.Compare(current, useStrongComparison: false));
        }
        return headers.IfModifiedSince is { } since && stamp.LastModified <= since;
    }

    private static IResult NotModified(HttpResponse response, RunFolderStamp stamp)
    {
        var headers = response.GetTypedHeaders();
        headers.ETag = new EntityTagHeaderValue(stamp.ETag);
        headers.LastModified = stamp.LastModified;
        return Results.StatusCode(StatusCodes.Status304NotModified);
    }
}
