using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// Deletes run folders (WorkspaceStore/{runId}) once they are older than Runs:RetentionDays, checking every hour, and
// prunes the expired cache files. A folder's age is the newest write time of any file inside it: the folder's own
// timestamp does not change when the ledger inside is rewritten, which is why runs used to be deleted 30-60 minutes
// after they started, sometimes while still running. Runs that are active in this process, and the example run, are
// never deleted. A kept archive (RunArchiveCache) is written when someone downloads the run; that is not activity, so
// neither the kept file nor the folder time it changes keeps the run longer, and the folder's own time counts only when
// it is empty. PurgeExpiredRuns is static so it can be unit-tested.
public class SessionCleanupWorker : BackgroundService
{
    private readonly ILogger<SessionCleanupWorker> _logger;
    private readonly RunStore _runs;
    private readonly RunsOptions _options;
    private readonly ReviewCache? _cache;
    private readonly TimeSpan _cleanupInterval = TimeSpan.FromHours(1);

    public SessionCleanupWorker(ILogger<SessionCleanupWorker> logger, RunStore runs, RunsOptions options, ReviewCache? cache = null)
    {
        _logger = logger;
        _runs = runs;
        _options = options;
        _cache = cache;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Run retention: results are kept for {Days} days.", _options.RetentionDays);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                PurgeExpiredRuns(_runs.WorkspaceRoot,
                    TimeSpan.FromDays(Math.Max(1, _options.RetentionDays)), DateTime.UtcNow,
                    id => _runs.IsActive(id) || _runs.IsDemoRun(id), _logger);
                int pruned = _cache?.Prune() ?? 0;
                if (pruned > 0) _logger.LogInformation("Removed {Count} expired cache file(s).", pruned);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred during the run cleanup pass.");
            }

            await Task.Delay(_cleanupInterval, stoppingToken);
        }
    }

    public static int PurgeExpiredRuns(string workspaceStore, TimeSpan retention, DateTime utcNow, Func<Guid, bool> isActive, ILogger? logger = null)
    {
        if (!Directory.Exists(workspaceStore)) return 0;
        DateTime cutoff = utcNow - retention;
        int deleted = 0;

        foreach (var dir in Directory.GetDirectories(workspaceStore))
        {
            if (Guid.TryParseExact(Path.GetFileName(dir), "N", out var runId) && isActive(runId)) continue;

            DateTime lastActivity = LastActivityUtc(dir);
            if (lastActivity >= cutoff) continue;

            try
            {
                Directory.Delete(dir, true);
                deleted++;
                logger?.LogInformation("Deleted expired run folder {DirName} (last activity {Last:u}).", Path.GetFileName(dir), lastActivity);
            }
            catch (Exception ex)
            {
                logger?.LogWarning("Skipped deleting run folder {DirName}: {Message}", Path.GetFileName(dir), ex.Message);
            }
        }
        return deleted;
    }

    public static DateTime LastActivityUtc(string dir)
    {
        var times = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .Where(f => !RunArchiveCache.IsCacheFile(Path.GetFileName(f)))
            .Select(f => File.GetLastWriteTimeUtc(f))
            .ToList();
        return times.Count == 0 ? Directory.GetLastWriteTimeUtc(dir) : times.Max();
    }
}
