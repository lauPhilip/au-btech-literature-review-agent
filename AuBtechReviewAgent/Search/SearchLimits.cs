using System;

namespace AuBtechReviewAgent;

// How many records a search asks a source for (issue #681). The cap is per source, and records dropped for their year
// or as duplicates do not use it up, so a request is what the source still needs. A round shares that over the strings
// left (this one included), at least one; a top-up asks the earlier limit plus what the source still needs.
public static class SearchLimits
{
    public static int Round(int cap, int kept, int stringsLeft) =>
        Math.Max(1, (int)Math.Ceiling(Math.Max(0, cap - kept) / (double)Math.Max(1, stringsLeft)));

    public static int TopUp(int before, int cap, int kept) => before + Math.Max(1, cap - kept);
}
