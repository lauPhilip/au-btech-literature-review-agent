using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// How much memory the server process held when a run reached a step (issue #980). Two runs on the same topic died with
// the server during Evidence, and the app logs only to the console, so nothing on file said whether memory was the
// cause. The run keeps one reading per step in its ledger and in progress-step.json, and /health gives the current
// one, so the next stop leaves a trace. The figures are of the whole process, which serves every run at once.
//
// Step is the run's progress step (RunProgress). WorkingSetMb is the physical memory the process holds, which an
// application pool's private memory limit is close to; GcHeapMb is the managed heap after the last garbage collection;
// PeakWorkingSetMb is the largest working set since the process started. A reading is cheap: no collection is forced.
// Append returns a new list, so a ledger being saved never sees the list change. Two marks are not progress steps but
// waits with no model call, so a run's timeline can name them (#1331): Queued when the run waits for a slot, and
// Retractions when the retraction check begins.
public sealed record MemoryReading(string Step, DateTime Utc, long WorkingSetMb, long GcHeapMb, long PeakWorkingSetMb)
{
    private const long Megabyte = 1024 * 1024;
    public const string Queued = "queued";
    public const string Retractions = "retractions";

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

    public static void Mark(ReviewState state, string step) => state.MemoryReadings = Append(state.MemoryReadings, Now(step));

    public static List<MemoryReading> Append(IEnumerable<MemoryReading>? readings, MemoryReading reading) =>
        (readings ?? Enumerable.Empty<MemoryReading>()).Append(reading).ToList();
}
