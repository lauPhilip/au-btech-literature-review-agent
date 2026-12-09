using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// A quick multivocal run, for development only (#1395): the planner keeps the plan's QuickRun only where the module is a
// preview (Development), so production never makes one. A whole run takes hours because every included source is
// scored, extracted, synthesised, written about and checked, so a quick run scores at most MaxGrey grey and MaxFormal
// academic sources of those screening included, and leaves the rest "Not assessed" with the reason on file. Which ones
// are scored is decided in code, seeded by the run's id as the audit sample is (MultivocalSecondScreening.Rank, with
// its own bar), so the same run scores the same sources. The protocol and the paper's method say that the run was
// capped, so it is never mistaken for a review to publish.
public static class MultivocalQuickRun
{
    public const int MaxGrey = 10;
    public const int MaxFormal = 6;

    public static string Reason => $"left out of this quick development run, which scores at most {MaxGrey} grey and {MaxFormal} academic sources";

    public static string ProtocolLine =>
        $"Quick development run: of the sources screening includes, at most {MaxGrey} grey and {MaxFormal} academic sources are scored and carried on, chosen in code with the run's seed; the others are not assessed. This run tests the tool and is not a review to publish.";

    public static string MethodSentence =>
        $"This was a quick development run of the tool, not a review to publish: of the sources screening included, at most {MaxGrey} grey and {MaxFormal} academic sources were scored and carried on, chosen in code with the run's seed, and the others were not assessed.";

    public static IReadOnlySet<string> Kept(string seed, IEnumerable<(string Address, bool Formal)> included)
    {
        var list = included.DistinctBy(s => s.Address, StringComparer.Ordinal).ToList();
        IEnumerable<string> Take(bool formal, int max) => list.Where(s => s.Formal == formal).Select(s => s.Address)
            .OrderBy(a => MultivocalSecondScreening.Rank(seed + "|quick", a), StringComparer.Ordinal).ThenBy(a => a, StringComparer.Ordinal).Take(max);
        return Take(false, MaxGrey).Concat(Take(true, MaxFormal)).ToHashSet(StringComparer.Ordinal);
    }
}
