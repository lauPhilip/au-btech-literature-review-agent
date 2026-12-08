using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// Where a run's time goes (#1035): the run's timeline worked out in code from its call log, written as run-timeline.json
// in the run folder and kept in run-metrics.json. No model is asked. Only calls with both StartedUtc and EndedUtc count,
// so a log written before EndedUtc was recorded gives an empty timeline (no calls, no stages) and no file.
//
// Per stage: the first start, the last end, the wall time between them, the busy time (when at least one of its calls
// ran), the summed call time, and the most of its calls that ran at once. For the run: the span from the first call's
// start to the last call's end, the time a model call was running, and the rest, when no call ran (search, full-text
// downloads, enrichment). The critical path is the chain of calls that set the run's length: it starts at the call
// that ended last and steps back each time to the call that ended latest before the current one started. Consecutive
// calls of one stage on the chain form one step; a step's wait is the time on the chain before its calls started when
// none of the chain's calls ran. Times are in milliseconds, instants in UTC with millisecond precision. A stage's
// SendBacks counts its calls that sent a rejected answer back (RetryForm set, #1037), and Efforts lists each model with
// the reasoning effort it was sent ("model: effort", or "model: none" when no effort was sent), so a stage that writes
// one output shows how often it was sent back and what effort it ran at.
public sealed class RunTimeline
{
    public const string FileName = "run-timeline.json";

    public int Calls { get; set; }
    public string? StartedUtc { get; set; }
    public string? EndedUtc { get; set; }
    public long SpanMs { get; set; }
    public long ModelBusyMs { get; set; }
    public long NoModelMs { get; set; }
    public int MostAtOnce { get; set; }
    public long CriticalPathMs { get; set; }
    public List<StageSpan> Stages { get; set; } = new();
    public List<CriticalStep> CriticalPath { get; set; } = new();

    public sealed class StageSpan
    {
        public string Stage { get; set; } = "";
        public int Calls { get; set; }
        public string FirstStartUtc { get; set; } = "";
        public string LastEndUtc { get; set; } = "";
        public long OffsetMs { get; set; }
        public long WallMs { get; set; }
        public long BusyMs { get; set; }
        public long CallMs { get; set; }
        public int MostAtOnce { get; set; }
        public long CriticalMs { get; set; }
        public int SendBacks { get; set; }
        public List<string> Efforts { get; set; } = new();
    }

    public sealed class CriticalStep
    {
        public string Stage { get; set; } = "";
        public int Calls { get; set; }
        public long CallMs { get; set; }
        public long WaitMs { get; set; }
    }

    private sealed record Span(string Stage, DateTime Start, DateTime End, bool SendBack = false, string Effort = "")
    {
        public long Ms => Millis(End - Start);
    }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static RunTimeline Build(IEnumerable<LlmCallRecord> calls)
    {
        var spans = calls.Select(ToSpan).OfType<Span>().OrderBy(s => s.Start).ThenBy(s => s.End).ToList();
        var timeline = new RunTimeline { Calls = spans.Count };
        if (spans.Count == 0) return timeline;

        DateTime first = spans[0].Start, last = spans.Max(s => s.End);
        timeline.StartedUtc = Format(first);
        timeline.EndedUtc = Format(last);
        timeline.SpanMs = Millis(last - first);
        timeline.ModelBusyMs = Busy(spans);
        timeline.NoModelMs = timeline.SpanMs - timeline.ModelBusyMs;
        timeline.MostAtOnce = MostAtOnceOf(spans);

        var chain = Chain(spans);
        timeline.CriticalPath = Steps(chain);
        timeline.CriticalPathMs = timeline.CriticalPath.Sum(s => s.CallMs + s.WaitMs);
        var onPath = chain.GroupBy(c => c.Stage).ToDictionary(g => g.Key, g => g.Sum(c => c.Ms), StringComparer.Ordinal);

        timeline.Stages = spans.GroupBy(s => s.Stage, StringComparer.Ordinal)
            .Select(g =>
            {
                var list = g.ToList();
                DateTime start = list.Min(s => s.Start), end = list.Max(s => s.End);
                return new StageSpan
                {
                    Stage = g.Key, Calls = list.Count, FirstStartUtc = Format(start), LastEndUtc = Format(end),
                    OffsetMs = Millis(start - first), WallMs = Millis(end - start), BusyMs = Busy(list), CallMs = list.Sum(s => s.Ms),
                    MostAtOnce = MostAtOnceOf(list), CriticalMs = onPath.GetValueOrDefault(g.Key),
                    SendBacks = list.Count(s => s.SendBack),
                    Efforts = list.Select(s => s.Effort).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
                };
            })
            .OrderBy(s => s.OffsetMs).ThenBy(s => s.Stage, StringComparer.Ordinal).ToList();
        return timeline;
    }

    public static async Task<RunTimeline?> WriteAsync(string folder, IEnumerable<LlmCallRecord> calls)
    {
        var timeline = Build(calls);
        if (timeline.Calls == 0) return null;
        await SafeFile.WriteAllTextAsync(Path.Join(folder, FileName), JsonSerializer.Serialize(timeline, Json));
        return timeline;
    }

    public static RunTimeline? OrNull(IEnumerable<LlmCallRecord> calls) => Build(calls) is { Calls: > 0 } t ? t : null;

    private static List<Span> Chain(List<Span> spans)
    {
        var chain = new List<Span>();
        var seen = new HashSet<Span>(ReferenceEqualityComparer.Instance);
        Span? current = spans.OrderByDescending(s => s.End).ThenBy(s => s.Start).First();
        while (current != null && seen.Add(current))
        {
            chain.Add(current);
            DateTime start = current.Start;
            current = spans.Where(s => s.End <= start && !seen.Contains(s))
                .OrderByDescending(s => s.End).ThenBy(s => s.Start).FirstOrDefault();
        }
        chain.Reverse();
        return chain;
    }

    private static List<CriticalStep> Steps(List<Span> chain)
    {
        var steps = new List<CriticalStep>();
        for (int i = 0; i < chain.Count; i++)
        {
            long wait = i == 0 ? 0 : Millis(chain[i].Start - chain[i - 1].End);
            if (steps.Count == 0 || steps[^1].Stage != chain[i].Stage)
                steps.Add(new CriticalStep { Stage = chain[i].Stage });
            steps[^1].Calls++;
            steps[^1].CallMs += chain[i].Ms;
            steps[^1].WaitMs += wait;
        }
        return steps;
    }

    private static long Busy(IEnumerable<Span> spans)
    {
        long total = 0;
        DateTime? from = null, to = null;
        foreach (var s in spans.OrderBy(s => s.Start))
        {
            if (to is DateTime end && s.Start <= end)
            {
                if (s.End > end) to = s.End;
                continue;
            }
            if (from is DateTime a && to is DateTime b) total += Millis(b - a);
            from = s.Start;
            to = s.End;
        }
        if (from is DateTime x && to is DateTime y) total += Millis(y - x);
        return total;
    }

    private static int MostAtOnceOf(IEnumerable<Span> spans)
    {
        var events = spans.SelectMany(s => new[] { (At: s.Start, Delta: 1), (At: s.End, Delta: -1) })
            .OrderBy(e => e.At).ThenBy(e => e.Delta);
        int running = 0, most = 0;
        foreach (var e in events)
        {
            running += e.Delta;
            most = Math.Max(most, running);
        }
        return most;
    }

    private static Span? ToSpan(LlmCallRecord call) =>
        Parse(call.StartedUtc) is DateTime start && Parse(call.EndedUtc) is DateTime end && end >= start
            ? new Span(string.IsNullOrEmpty(call.Stage) ? "unlabelled" : call.Stage, start, end,
                !string.IsNullOrEmpty(call.RetryForm), $"{call.ModelRequested}: {call.ReasoningEffort ?? "none"}")
            : null;

    public static DateTime? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (DateTime.TryParseExact(text, LlmCallRecord.TimeFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var exact)) return exact;
        return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var any)
            ? any : null;
    }

    private static string Format(DateTime t) => t.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

    private static long Millis(TimeSpan span) => (long)Math.Round(span.TotalMilliseconds);
}
