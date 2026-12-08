using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// Issue #1035: the run timeline worked out from hand-made call lists. Times are seconds after 10:00:00 on one day, so
// the expected spans, overlaps and the critical path can be read off the test. A log without end times gives an empty
// timeline and no file. A call with a RetryForm is a send-back, counted per stage with the efforts each model was sent.
public class RunTimelineTests
{
    private static readonly DateTime Zero = new(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);

    private static LlmCallRecord Call(string stage, double from, double to, string? retry = null, string? effort = null) => new()
    {
        Stage = stage,
        ModelRequested = "main",
        ReasoningEffort = effort,
        RetryForm = retry,
        StartedUtc = Zero.AddSeconds(from).ToString(LlmCallRecord.TimeFormat, System.Globalization.CultureInfo.InvariantCulture),
        EndedUtc = Zero.AddSeconds(to).ToString(LlmCallRecord.TimeFormat, System.Globalization.CultureInfo.InvariantCulture),
        DurationMs = (long)((to - from) * 1000),
    };

    private static readonly LlmCallRecord[] Run =
    {
        Call("screening", 0, 4), Call("screening", 1, 5), Call("screening", 2, 3),
        Call("extraction", 20, 30), Call("extraction", 22, 26),
        Call("citation-check", 25, 27),
        Call("discussion", 31, 41),
        Call("style", 41, 44, effort: "low"), Call("style", 41, 43, "edit", "high"),
    };

    [Fact]
    public void EachStageHasItsSpanItsBusyTimeAndHowManyCallsRanAtOnce()
    {
        var t = RunTimeline.Build(Run);

        Assert.Equal(9, t.Calls);
        Assert.Equal("2026-12-06T10:00:00.000Z", t.StartedUtc);
        Assert.Equal("2026-12-06T10:00:44.000Z", t.EndedUtc);
        Assert.Equal(44000, t.SpanMs);
        Assert.Equal(5000 + 10000 + 13000, t.ModelBusyMs);
        Assert.Equal(44000 - 28000, t.NoModelMs);
        Assert.Equal(3, t.MostAtOnce);
        Assert.Equal(new[] { "screening", "extraction", "citation-check", "discussion", "style" }, t.Stages.Select(s => s.Stage));

        var screening = t.Stages[0];
        Assert.Equal((3, 0L, 5000L, 5000L, 9000L, 3), (screening.Calls, screening.OffsetMs, screening.WallMs, screening.BusyMs, screening.CallMs, screening.MostAtOnce));
        var extraction = t.Stages[1];
        Assert.Equal((2, 20000L, 10000L, 10000L, 14000L, 2), (extraction.Calls, extraction.OffsetMs, extraction.WallMs, extraction.BusyMs, extraction.CallMs, extraction.MostAtOnce));
        Assert.Equal("2026-12-06T10:00:20.000Z", extraction.FirstStartUtc);
        Assert.Equal("2026-12-06T10:00:30.000Z", extraction.LastEndUtc);
        Assert.Equal((0, "main: none"), (extraction.SendBacks, string.Join("; ", extraction.Efforts)));
        var style = t.Stages[^1];
        Assert.Equal((1, "main: high; main: low"), (style.SendBacks, string.Join("; ", style.Efforts)));
    }

    [Fact]
    public void TheCriticalPathStepsBackFromTheLastCallToTheCallThatEndedLatestBeforeEachStart()
    {
        var t = RunTimeline.Build(Run);

        Assert.Equal(new[] { "screening", "extraction", "discussion", "style" }, t.CriticalPath.Select(s => s.Stage));
        Assert.Equal(new[] { 1, 1, 1, 1 }, t.CriticalPath.Select(s => s.Calls));
        Assert.Equal(new[] { 4000L, 10000L, 10000L, 3000L }, t.CriticalPath.Select(s => s.CallMs));
        Assert.Equal(new[] { 0L, 15000L, 1000L, 0L }, t.CriticalPath.Select(s => s.WaitMs));
        Assert.Equal(43000, t.CriticalPathMs);
        Assert.Equal(0, t.Stages.Single(s => s.Stage == "citation-check").CriticalMs);
        Assert.Equal(10000, t.Stages.Single(s => s.Stage == "discussion").CriticalMs);
    }

    public static TheoryData<string, string, long> Paths => new()
    {
        { "discussion 0-10, discussion 12-20, closing 20-25", "discussion x2 wait 2000, closing x1 wait 0", 25000 },
        { "style 5-5, style 5-5, closing 0-4", "closing x1 wait 0, style x2 wait 1000", 5000 },
        { "a 0-10, b 2-4, c 10-12", "a x1 wait 0, c x1 wait 0", 12000 },
        { "a 0-3, b 5-8, c 1-9", "c x1 wait 0", 8000 },
    };

    [Theory]
    [MemberData(nameof(Paths))]
    public void ThePathFollowsTheCallsThatSetTheRunsLength(string calls, string path, long pathMs)
    {
        var list = calls.Split(", ").Select(c => c.Split(' ', '-')).Select(p => Call(p[0], double.Parse(p[1]), double.Parse(p[2]))).ToList();

        var t = RunTimeline.Build(list);

        Assert.Equal(path, string.Join(", ", t.CriticalPath.Select(s => $"{s.Stage} x{s.Calls} wait {s.WaitMs}")));
        Assert.Equal(pathMs, t.CriticalPathMs);
    }

    [Fact]
    public async Task AnOldLogWithoutEndTimesGivesAnEmptyTimelineAndNoFile()
    {
        var old = Run.Select(c => new LlmCallRecord { Stage = c.Stage, StartedUtc = c.StartedUtc, DurationMs = c.DurationMs }).ToList();

        var t = RunTimeline.Build(old);
        Assert.Equal(0, t.Calls);
        Assert.Empty(t.Stages);
        Assert.Empty(t.CriticalPath);
        Assert.Null(RunTimeline.OrNull(old));

        string folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            Assert.Null(await RunTimeline.WriteAsync(folder, old));
            Assert.False(File.Exists(Path.Join(folder, RunTimeline.FileName)));
            Assert.NotNull(await RunTimeline.WriteAsync(folder, Run));
            Assert.Contains("\"CriticalPath\"", File.ReadAllText(Path.Join(folder, RunTimeline.FileName)));
        }
        finally { Directory.Delete(folder, true); }
    }
}
