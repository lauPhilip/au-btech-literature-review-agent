using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// A kind of literature review, done by its own recognised method. Every method shares TraceableAI's core (every
// claim grounded in a quote from a source, every decision on file); what differs is which sources count, which
// stages run and which reporting standard the report follows. Only methods with a published reporting guideline
// are listed, so each one stands for a real, citable method.
//
// A card is declared by the module that runs it (IReviewModule.Cards), so a card cannot exist without code behind it.
// Today only the PRISMA 2020 systematic review runs; the others are shown on the start page as "coming soon", and
// switching one on means setting Available once its module supports it. The systematic key is the default, and the
// method of every older run. ReviewMethods orders the cards for the start page and decides what the systematic review's
// form may run: a card that is switched on and belongs to the systematic module. An older link, an unknown key or a card
// of another module, such as "grey", whose review has its own pages, falls back to the default and is never run by the
// PRISMA engine. A card in preview (ReviewModulesOptions, Development only) runs here too when the caller passes the
// options, so the rapid card can be tried on a developer's machine while it stays off in production.
public sealed record ReviewMethod(
    string Key,
    string Name,
    string Standard,
    string StandardReference,
    string StandardUrl,
    string Summary,
    IReadOnlyList<string> Highlights,
    bool Available)
{
    public const string SystematicKey = "systematic";
}

public static class ReviewMethods
{
    private static readonly string[] StartPageOrder = { ReviewMethod.SystematicKey, "multivocal", "rapid", "living", "grey" };

    public static readonly IReadOnlyList<ReviewMethod> All = ReviewModules.All
        .SelectMany(m => m.Cards)
        .OrderBy(c => Array.IndexOf(StartPageOrder, c.Key) is var i and >= 0 ? i : int.MaxValue)
        .ToList();

    public static ReviewMethod Default => All.First(m => m.Key == ReviewMethod.SystematicKey);

    public static ReviewMethod? Find(string? key) =>
        All.FirstOrDefault(m => m.Key.Equals(key?.Trim() ?? "", StringComparison.OrdinalIgnoreCase));

    public static ReviewMethod AvailableOrDefault(string? key, ReviewModulesOptions? modules = null) =>
        Find(key) is { } m && RunsHere(m, modules) ? m : Default;

    public static bool RunsHere(ReviewMethod method, ReviewModulesOptions? modules = null) =>
        (method.Available || modules?.IsPreview(method) == true) && ReviewModules.ForCard(method.Key).Key == ReviewMethod.SystematicKey;
}
