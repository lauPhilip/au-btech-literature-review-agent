using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// The living review's plan (decision 0029, docs/roadmap/living-review.md, step L2): how often it is searched again, and
// when it stops being living. PRISMA-LSR item L1 (Akl et al., 2024, BMJ 387:e079183) asks for the planned search
// schedule, the triggers for a new version and the plan for retiring. The owner starts each update, so the cadence is a
// plan the paper reports against, not a server timer: the server keeps no key between updates (decision 0009). The
// triggers are fixed in code, so every living run is reported the same way: a new included study, an included study
// found retracted, or a change to the method. A review retires on its end date, after RetireAfterQuietUpdates updates in
// a row that include nothing new, or when its owner retires it. Problems names each broken rule in plain words, starting
// with the form field's label, so the form can take the reviewer to the field. An update keeps the plan it was given at
// version 1, so only the date's form is checked again: an update may come less than one cadence before the end date, and
// one after the end date is refused when it is seeded (PrismaReviewEngine.SeedUpdateAsync, #1493).
public sealed record LivingPlan(string Cadence = LivingProfile.DefaultCadence, string? EndDate = null, int RetireAfterQuietUpdates = LivingProfile.DefaultQuietUpdates);

public static class LivingProfile
{
    public const string Key = "living";
    public const string DefaultCadence = "quarterly";
    public const int DefaultQuietUpdates = 3;
    public const int MaxQuietUpdates = 12;
    public const int MaxYearsAhead = 10;

    public static readonly IReadOnlyList<(string Key, string Label, int Months)> Cadences = new[]
    {
        ("monthly", "Monthly", 1),
        ("quarterly", "Quarterly", 3),
        ("six-monthly", "Twice a year", 6),
        ("yearly", "Yearly", 12),
    };

    public static readonly IReadOnlyList<string> Triggers = new[]
    {
        "an update includes a new study",
        "an included study is found retracted",
        "the method changes",
    };

    public static bool Applies(ReviewRequest request) => IsLiving(request.Method);

    public static bool IsLiving(string? method) => (method ?? "").Trim().Equals(Key, StringComparison.OrdinalIgnoreCase);

    public static LivingPlan PlanOf(ReviewRequest request) => request.Living ?? new LivingPlan();

    public static int MonthsOf(string? cadence) =>
        Cadences.FirstOrDefault(c => c.Key.Equals((cadence ?? "").Trim(), StringComparison.OrdinalIgnoreCase)).Months;

    public static string LabelOf(string? cadence) =>
        Cadences.FirstOrDefault(c => c.Key.Equals((cadence ?? "").Trim(), StringComparison.OrdinalIgnoreCase)).Label ?? "";

    public static string EveryOf(string? cadence) => MonthsOf(cadence) switch
    {
        1 => "every month",
        12 => "every year",
        int months => $"every {months} months",
    };

    public static DateTime NextDue(DateTime fromUtc, string? cadence) => fromUtc.Date.AddMonths(Math.Max(1, MonthsOf(cadence)));

    public static DateTime? EndDateOf(LivingPlan plan) =>
        DateTime.TryParseExact((plan.EndDate ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var end)
            ? end.Date : null;

    public static LivingPlan Clean(LivingPlan plan) => plan with
    {
        Cadence = (plan.Cadence ?? "").Trim().ToLowerInvariant(),
        EndDate = string.IsNullOrWhiteSpace(plan.EndDate) ? null : plan.EndDate.Trim(),
    };

    public static IReadOnlyList<string> Problems(ReviewRequest request, DateTime todayUtc)
    {
        var problems = new List<string>();
        var plan = Clean(PlanOf(request));
        if (MonthsOf(plan.Cadence) == 0)
            problems.Add($"Update every: choose one of {string.Join(", ", Cadences.Select(c => c.Key))}.");
        if (plan.RetireAfterQuietUpdates < 1 || plan.RetireAfterQuietUpdates > MaxQuietUpdates)
            problems.Add($"Quiet updates: give a number from 1 to {MaxQuietUpdates}.");
        if (plan.EndDate != null)
        {
            if (EndDateOf(plan) is not { } end)
                problems.Add("End date: write it as year-month-day, such as 2028-12-31.");
            else if (request.UpdatesEarlierVersion)
                return problems;
            else if (end <= NextDue(todayUtc, plan.Cadence))
                problems.Add("End date: it must come after the first planned update, or the review is never updated.");
            else if (end > todayUtc.Date.AddYears(MaxYearsAhead))
                problems.Add($"End date: at most {MaxYearsAhead} years ahead.");
        }
        return problems;
    }
}
