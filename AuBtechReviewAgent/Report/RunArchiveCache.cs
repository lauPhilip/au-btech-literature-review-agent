using System;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// Keeps the archive of a finished run in its folder, so a repeat download does not build the zip again (#306). The kept
// zip is exactly what RunArchive made, written to a file in the run folder (never to memory) and named after the
// folder's RunFolderStamp: a note, a re-check or any other change to the folder gives a new stamp, and the next
// download builds a fresh archive and replaces the old one. The name ends in .tmp, which the archive, the stamp and the
// clean-up's age of a run all leave out, and the kept zip goes when the run folder is deleted. Only a run with a header
// that is not running and has ended (for the multivocal review, a checked run) is kept, and only when nothing in the
// folder changed while it was built; a copy that is not kept is deleted when its stream is closed. Keeping the archive
// only saves time: when it fails, the download goes on without it.
public static class RunArchiveCache
{
    public const string Prefix = "archive-cache-";
    public const string Suffix = ".zip.tmp";

    private static ILogger _log => AppLog.For("AuBtechReviewAgent.RunArchiveCache");

    public static string FileName(RunFolderStamp stamp) => Prefix + stamp.Key + Suffix;

    public static bool IsCacheFile(string fileName) =>
        fileName.StartsWith(Prefix, StringComparison.Ordinal) && fileName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);

    public static bool IsFinished(RunHeader? header, bool active) =>
        header != null && !active &&
        (header.Module == "multivocal" ? header.Stage == MultivocalWriter.StageChecked : PrismaReviewEngine.IsFinishedStage(header.Stage));

    public static Stream? GetOrBuild(string folder, RunFolderStamp stamp, bool finished, Func<Stream, bool> write)
    {
        string path = Path.Join(folder, FileName(stamp));
        if (finished)
        {
            try { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
            catch (FileNotFoundException) { _log.LogDebug("Archive cache: no kept archive for this stamp yet"); }
            catch (IOException ex) { _log.LogWarning("Archive cache: could not read the kept archive: {Message}", ex.GetType().Name); }
        }

        string part = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool written;
        try
        {
            using var file = new FileStream(part, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete, 81920);
            written = write(file) && file.Length > 0;
        }
        catch
        {
            TryDelete(part);
            throw;
        }
        if (!written)
        {
            TryDelete(part);
            return null;
        }
        if (finished && RunFolderStamp.Of(folder)?.ETag == stamp.ETag && Keep(folder, part, path))
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, FileOptions.DeleteOnClose);
    }

    private static bool Keep(string folder, string part, string path)
    {
        try
        {
            File.Move(part, path, overwrite: true);
            foreach (var old in Directory.EnumerateFiles(folder, Prefix + "*" + Suffix).Where(f => !string.Equals(Path.GetFileName(f), Path.GetFileName(path), StringComparison.Ordinal)))
                File.Delete(old);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning("Archive cache: could not keep the archive: {Message}", ex.GetType().Name);
            return File.Exists(path) && !File.Exists(part);
        }
    }

    private static void TryDelete(string part)
    {
        try { File.Delete(part); }
        catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
        {
            _log.LogDebug("Archive cache: a part file stays until the run folder goes: {Message}", cleanup.GetType().Name);
        }
    }
}
