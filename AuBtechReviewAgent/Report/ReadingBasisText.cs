using System;

namespace AuBtechReviewAgent;

// What the included studies were read from, said in code for the front-matter facts and the limitations of the review
// (issues #1171 and #1183). A study is read in full text, from its abstract only, or not at all, when it has neither
// (the extraction's "no text"). The model's abstract once said "thirty-nine sources read from abstracts" where 26 were,
// and the methods counted a study with no text as read from its abstract; both now get the three counts from here.
public static class ReadingBasisText
{
    public static string FrontMatterFact(ReviewState state)
    {
        var s = state.Stats;
        int noText = PrismaFlowCounts.NoTextOf(state);
        int abstractOnly = Math.Max(0, s.Included - s.FullTextRetrieved - noText);
        string none = noText == 0 ? "" : $" {Count(noText)} {(noText == 1 ? "has" : "have")} neither an abstract nor a full text, so nothing was read from {(noText == 1 ? "it" : "them")}.";
        if (s.FullTextRetrieved == 0 && noText == 0) return "No included study was read in full text; all were read from their abstracts.";
        return $"Included studies read in full text: {s.FullTextRetrieved} of {s.Included}; read from their abstracts only: {abstractOnly}.{none} " +
               "Any count of the studies read from abstracts or in full must be these.";
    }

    public static string? NoTextSentence(int noText) => noText switch
    {
        0 => null,
        1 => "One included study had neither an abstract nor an open-access full text, so nothing was read or extracted from it. ",
        _ => $"Of the included studies, {noText} had neither an abstract nor an open-access full text, so nothing was read or extracted from them. ",
    };

    private static string Count(int n) => n == 1 ? "One" : n.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
