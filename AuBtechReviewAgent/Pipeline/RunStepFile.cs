using System;
using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The step a run is on, saved in its folder each time the step changes (issue #981). The ledger is saved only at a few
// points, so a run stopped by a server restart while writing was marked as stopped at Evidence, the step the ledger last
// held. This small file is written on its own, so saving it never serialises the ledger while the run is changing it,
// and the restart check reads it back into the ledger of the run it marks as interrupted, only when the saved step is
// further along the run's plan than the ledger's. With the step goes the server's memory when it began (issue #980), also
// for a run that keeps no ReviewStats, such as a multivocal run, so a stop with the server leaves a trace. The file is a
// help for a restart, never a reason to stop the run: a missing folder or a failed write is skipped.
public static class RunStepFile
{
    public const string FileName = "progress-step.json";

    private sealed record Saved(string Step, double Fraction, string Detail, DateTime SavedUtc, MemoryReading? Memory = null);

    public static void Save(string folder, ReviewStats stats, MemoryReading? memory = null)
    {
        Saved saved;
        lock (stats) saved = new Saved(stats.ProgressStep, stats.ProgressFraction, stats.ProgressDetail, DateTime.UtcNow, memory);
        Write(folder, saved);
    }

    public static void Save(string folder, string step, MemoryReading? memory) =>
        Write(folder, new Saved(step, 0, "", DateTime.UtcNow, memory));

    private static void Write(string folder, Saved saved)
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            string path = Path.Join(folder, FileName), temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(saved));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.For(nameof(RunStepFile)).LogDebug("The step file was not saved: {Message}", PrismaReviewEngine.SanitizeLogMessage(ex.Message));
        }
    }

    public static bool ApplyTo(string folder, ReviewStats stats)
    {
        Saved? saved;
        try
        {
            string path = Path.Join(folder, FileName);
            if (!File.Exists(path)) return false;
            saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
        if (saved == null || string.IsNullOrEmpty(saved.Step) || !RunProgress.Steps.ContainsKey(saved.Step)) return false;
        int savedAt = stats.ProgressPlan.IndexOf(saved.Step), ledgerAt = stats.ProgressPlan.IndexOf(stats.ProgressStep);
        if (savedAt < 0 || savedAt < ledgerAt || (savedAt == ledgerAt && saved.Fraction <= stats.ProgressFraction)) return false;
        stats.ProgressStep = saved.Step;
        stats.ProgressFraction = Math.Clamp(saved.Fraction, 0, 1);
        stats.ProgressDetail = saved.Detail;
        return true;
    }

    public static MemoryReading? LastMemory(string folder)
    {
        try
        {
            string path = Path.Join(folder, FileName);
            return File.Exists(path) ? JsonSerializer.Deserialize<Saved>(File.ReadAllText(path))?.Memory : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public static string? StepTitle(ReviewStats stats, string stage)
    {
        if (!RunProgress.Steps.ContainsKey(stats.ProgressStep ?? "")) return null;
        int current = ReviewSteps.Current(stats, stage);
        return current is >= 0 and < ReviewSteps.Count ? ReviewSteps.All[current].Title : null;
    }
}
