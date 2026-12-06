using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// A pilot check of the criteria during screening: when more than half of the first 30 sources of a pool are included by
// the first screening, the criteria may be broad, and a warning is written to the screening file and shown on the run
// view. A smaller pool is not checked. It never stops the run and asks the model nothing. "First" is the order of the
// search ledger, not the order the parallel calls happened to finish, so the same run always gives the same warning.
public static class MultivocalPilotCheck
{
    public const int PilotSize = 30;

    public const double BroadShare = 0.5;

    public static string? Warning(IEnumerable<bool> firstIncluded, bool formal)
    {
        var pilot = firstIncluded.Take(PilotSize).ToList();
        if (pilot.Count < PilotSize) return null;
        int included = pilot.Count(i => i);
        if (included <= PilotSize * BroadShare) return null;
        string pool = formal ? "academic" : "grey";
        return $"More than half of the first {PilotSize} {pool} sources were included at the first screening ({included} of {PilotSize}). The criteria may be broad.";
    }
}
