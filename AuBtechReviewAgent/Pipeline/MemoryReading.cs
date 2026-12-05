using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

/// <summary>
/// How much memory the server process held when a run reached a step (issue #980). Two runs on the same topic died with
/// the server during Evidence, and the app logs only to the console, so nothing on file said whether memory was the
/// cause. The run keeps one reading per step in its ledger and in progress-step.json, and /health gives the current
/// one, so the next stop leaves a trace. The figures are of the whole process, which serves every run at once.
/// </summary>
/// <param name="Step">The run's progress step when it was read (<see cref="RunProgress"/>).</param>
/// <param name="WorkingSetMb">The process's working set: the physical memory it holds, which an application pool's private memory limit is close to.</param>
/// <param name="GcHeapMb">The managed heap after the last garbage collection.</param>
/// <param name="PeakWorkingSetMb">The largest working set the process has had since it started.</param>
public sealed record MemoryReading(string Step, DateTime Utc, long WorkingSetMb, long GcHeapMb, long PeakWorkingSetMb)
{
    private const long Megabyte = 1024 * 1024;

    /// <summary>A reading of the process now, for <paramref name="step"/>. Cheap: no collection is forced.</summary>
    public static MemoryReading Now(string step, DateTime? utcNow = null)
    {
        long peak;
        try
        {
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            peak = process.PeakWorkingSet64;
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException or System.ComponentModel.Win32Exception)
        {
            peak = 0;
        }
        return new MemoryReading(step, utcNow ?? DateTime.UtcNow, Environment.WorkingSet / Megabyte,
            GC.GetGCMemoryInfo().HeapSizeBytes / Megabyte, peak / Megabyte);
    }

    /// <summary>The readings with <paramref name="reading"/> added, as a new list, so a ledger being saved never sees the list change.</summary>
    public static List<MemoryReading> Append(IEnumerable<MemoryReading>? readings, MemoryReading reading) =>
        (readings ?? Enumerable.Empty<MemoryReading>()).Append(reading).ToList();
}
