using System.Text.Json;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #980: the server's memory at each step of a run, so the next stop leaves a trace.</summary>
public class MemoryReadingTests
{
    [Fact]
    public void AReadingOfTheProcessHasPlausibleFigures()
    {
        var at = new DateTime(2026, 12, 5, 9, 29, 0, DateTimeKind.Utc);
        var r = MemoryReading.Now(RunProgress.Extraction, at);
        Assert.Equal((RunProgress.Extraction, at), (r.Step, r.Utc));
        Assert.True(r.WorkingSetMb > 0);
        Assert.True(r.GcHeapMb >= 0);
        Assert.True(r.PeakWorkingSetMb == 0 || r.PeakWorkingSetMb >= r.WorkingSetMb / 2);
    }

    [Fact]
    public void AppendingGivesANewListAndTheLedgerKeepsTheReadings()
    {
        var first = new List<MemoryReading> { new("search", DateTime.UtcNow, 300, 120, 310) };
        var both = MemoryReading.Append(first, new MemoryReading("screening", DateTime.UtcNow, 420, 200, 430));
        Assert.Single(first);
        Assert.Equal(new[] { "search", "screening" }, both.Select(r => r.Step));

        var state = new ReviewState { MemoryReadings = both };
        var back = JsonSerializer.Deserialize<ReviewState>(JsonSerializer.Serialize(state))!;
        Assert.Equal(both, back.MemoryReadings);
        Assert.Empty(JsonSerializer.Deserialize<ReviewState>("{}")!.MemoryReadings); // a run made before has none
    }
}
