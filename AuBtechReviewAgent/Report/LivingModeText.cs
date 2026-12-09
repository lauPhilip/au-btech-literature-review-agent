using System;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// What the protocol says about a living review's plan (step L2 of the living review, decision 0029), written in code
// from the request, never by the model. PRISMA-LSR item L1 (Akl et al., 2024, BMJ 387:e079183) asks for the planned
// search schedule, the triggers for a new version and the plan for retiring; the protocol states all three before the
// first search, so a later version can be held to them. The text is empty for any run that is not living.
public static class LivingModeText
{
    public static string Protocol(ReviewRequest request, DateTime createdUtc)
    {
        if (!LivingProfile.Applies(request)) return "";
        var plan = LivingProfile.Clean(LivingProfile.PlanOf(request));
        string due = LivingProfile.NextDue(createdUtc, plan.Cadence).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string end = LivingProfile.EndDateOf(plan) is { } date ? $"on {date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}, " : "";
        string quiet = plan.RetireAfterQuietUpdates == 1 ? "after one update" : $"after {plan.RetireAfterQuietUpdates} updates in a row";
        return $"- Living review plan (PRISMA-LSR item L1): searched again {LivingProfile.EveryOf(plan.Cadence)}, with the first update due by {due}. " +
            $"A new version is made when {Or(LivingProfile.Triggers)}; an update that finds none of these gives a short update note instead. " +
            $"The review retires {end}{quiet} that include no new study, or when its owner retires it. " +
            "Each update is started by the owner, who brings the model key; the server keeps no key between updates.";
    }

    private static string Or(System.Collections.Generic.IReadOnlyList<string> items) =>
        items.Count < 2 ? string.Join("", items) : $"{string.Join(", ", items.Take(items.Count - 1))} or {items[^1]}";
}
