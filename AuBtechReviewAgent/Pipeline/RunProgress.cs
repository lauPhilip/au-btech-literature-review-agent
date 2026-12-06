using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The steps a run goes through as the dashboard shows them, how much of the run each one takes, and the overall
// percentage. The engine sets the current step, how far it is (0 to 1), a short detail and what it works on now (the
// subject, live only) in ReviewStats; the percentage is computed from those, so it only moves forward. Optional steps
// are in a run's plan only when they were asked for. The Writing step is made of phases (outline and draft, coding,
// codebook, theme subsections, discussion, peer review, artifact), and so is Citation checks (first check, second
// check, repair).
//
// The dashboard gets progress from live events and from the saved ledger it re-reads every few seconds. The ledger is
// saved less often, so it can be behind; for the same run the view keeps whichever is further along, so the bar never
// moves back, and keeps the subject on screen, which the ledger never holds. The engine keeps each running run's live
// counters, so a page opened mid-run shows the step the run is really in; a reader locks the object while reading it.
// Reporting progress only changes those counters and is cheap inside loops: a step change is always sent, updates within
// a step at most every 400 ms, and within a step the bar never goes back (parallel work can report out of order). When
// the step the run page shows changes, it is saved to the step file (#981) with the server's memory as it begins
// (#980), in the ledger and in the step file, which a crash cannot lose.
public static class RunProgress
{
    public const string Search = "search";
    public const string Screening = "screening";
    public const string Chaining = "chaining";
    public const string Review = "review";
    public const string FullText = "fulltext";
    public const string Extraction = "extraction";
    public const string Synthesis = "synthesis";
    public const string Checking = "checking";
    public const string Done = "done";

    public static readonly IReadOnlyDictionary<string, (string Label, int Weight)> Steps = new Dictionary<string, (string, int)>
    {
        [Search] = ("Search", 8),
        [Screening] = ("Screening", 25),
        [Chaining] = ("Citation chaining", 12),
        [Review] = ("Your screening review", 2),
        [FullText] = ("Full texts", 8),
        [Extraction] = ("Extraction and appraisal", 15),
        [Synthesis] = ("Writing", 25),
        [Checking] = ("Citation checks", 15),
    };

    public static List<string> Plan(bool citationChaining, bool humanReview)
    {
        var plan = new List<string> { Search, Screening };
        if (citationChaining) plan.Add(Chaining);
        if (humanReview) plan.Add(Review);
        plan.AddRange(new[] { FullText, Extraction, Synthesis, Checking });
        return plan;
    }

    public static int Percent(ReviewStats stats)
    {
        if (stats.ProgressStep == Done || stats.ProcessingStage == PrismaReviewEngine.StageComplete) return 100;
        var plan = stats.ProgressPlan.Count > 0 ? stats.ProgressPlan : Plan(false, false);
        int total = plan.Sum(s => Steps.TryGetValue(s, out var d) ? d.Weight : 0);
        int index = plan.IndexOf(stats.ProgressStep);
        if (total == 0 || index < 0) return 0;
        double done = plan.Take(index).Sum(s => Steps[s].Weight) + Steps[plan[index]].Weight * Math.Clamp(stats.ProgressFraction, 0, 1);
        return (int)Math.Floor(done * 100 / total);
    }

    public static ReviewStats KeepFurthest(ReviewStats? shown, ReviewStats incoming)
    {
        if (shown == null || shown.RunStartedUtc == null || shown.RunStartedUtc != incoming.RunStartedUtc) return incoming;
        if (Position(incoming) < Position(shown))
        {
            incoming.ProgressStep = shown.ProgressStep;
            incoming.ProgressFraction = shown.ProgressFraction;
            incoming.ProgressDetail = shown.ProgressDetail;
        }
        if (incoming.ProgressSubject.Length == 0 && incoming.ProgressStep == shown.ProgressStep) incoming.ProgressSubject = shown.ProgressSubject;
        return incoming;
    }

    private static double Position(ReviewStats s) =>
        s.ProgressStep == Done ? double.MaxValue : s.ProgressPlan.IndexOf(s.ProgressStep) + Math.Clamp(s.ProgressFraction, 0, 0.999);

    public static string StateOf(ReviewStats stats, string step)
    {
        if (stats.ProgressStep == Done || stats.ProcessingStage == PrismaReviewEngine.StageComplete) return "done";
        int current = stats.ProgressPlan.IndexOf(stats.ProgressStep), index = stats.ProgressPlan.IndexOf(step);
        if (current < 0 || index < 0) return "pending";
        return index < current ? "done" : index == current ? "current" : "pending";
    }

    public static double Phase(double[] boundaries, int phase, double within) =>
        boundaries[phase] + (boundaries[phase + 1] - boundaries[phase]) * Math.Clamp(within, 0, 1);

    public static readonly double[] SynthesisPhases = { 0, 0.15, 0.45, 0.5, 0.8, 0.87, 0.93, 1 };
    public static readonly double[] CheckingPhases = { 0, 0.6, 0.75, 1 };
}

public partial class PrismaReviewEngine
{
    private readonly ConcurrentDictionary<Guid, long> _lastProgressTicks = new();

    private readonly ConcurrentDictionary<Guid, ReviewStats> _liveStats = new();

    public ReviewStats? LiveStats(Guid runId) => _liveStats.TryGetValue(runId, out var stats) ? stats : null;
    private static readonly long ProgressInterval = TimeSpan.FromMilliseconds(400).Ticks;

    private void ReportProgress(Guid runId, ReviewState state, string step, double fraction, string detail = "", string subject = "")
    {
        var stats = state.Stats;
        _liveStats[runId] = stats;
        bool stepChanged, shownStepChanged;
        lock (stats)
        {
            int shownBefore = ReviewSteps.Current(stats, "");
            stepChanged = stats.ProgressStep != step;
            double value = Math.Clamp(fraction, 0, 1);
            stats.ProgressFraction = stepChanged ? value : Math.Max(stats.ProgressFraction, value);
            stats.ProgressStep = step;
            stats.ProgressDetail = detail;
            stats.ProgressSubject = subject;
            shownStepChanged = stepChanged || ReviewSteps.Current(stats, "") != shownBefore;
        }
        if (shownStepChanged)
        {
            var memory = MemoryReading.Now(step);
            state.MemoryReadings = MemoryReading.Append(state.MemoryReadings, memory);
            RunStepFile.Save(GetWorkspaceFolderPath(runId), stats, memory);
        }
        long now = DateTime.UtcNow.Ticks;
        long last = _lastProgressTicks.GetOrAdd(runId, 0);
        if (!stepChanged && now - last < ProgressInterval) return;
        _lastProgressTicks[runId] = now;
        OnProgressUpdated?.Invoke(runId, stats);
    }

    private static string Of(int done, int total, string noun) => $"{done} of {total} {noun}";
}
