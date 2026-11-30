namespace AuBtechReviewAgent;

/// <summary>
/// TraceableAI and Elicit (issue #629), the closest of the tools compared. Elicit publishes test results, so the
/// answer here is this site's own numbers over every finished review (/citation-numbers), not a counter-claim.
/// </summary>
public static class CompareElicit
{
    public const string Path = Compare.BasePath + "/elicit";

    public static readonly Guides.Page Page = new(
        Path,
        "TraceableAI and Elicit",
        "Compare",
        "TraceableAI and Elicit",
        "How TraceableAI compares with Elicit for a review. It says where Elicit is strong, what its tests show, and how each tool checks the text it writes.",
        $"Elicit is the tool closest to TraceableAI. Both run much of a review by themselves, and both show where their claims come from. This page says where Elicit is ahead and where the two differ. We read Elicit's pages, and one study of it, on {Compare.Checked}.",
        new Guides.Section[]
        {
            new("what", "What Elicit is", new[]
            {
                "Elicit is a paid research assistant with a free plan. Its review flow finds papers, screens them, pulls data into tables and writes a report. Its AI can work next to two human screeners, or take the place of the second one.",
                "On the day we looked, paid plans started at 11 dollars a month. The Pro plan screens up to 5,000 papers. Its price page showed two prices for Pro, 39 and 49 dollars a month, without saying which applies when.",
            }),
            new("strengths", "Where Elicit is strong", new[]
            {
                "Elicit publishes how well it does. In May 2026 it reported that one search found 95 percent of the studies a set of Cochrane reviews included. It gave 97 percent for abstract screening, 99.5 percent for full texts, and 96 percent for the data it pulls out of papers.",
                "It keeps a reason and a quote from the paper for every screening choice, and it exports a PRISMA flow diagram. It says its keyword searches give the same result each time they are run. These are real strengths, and a team should weigh them.",
                "An outside test is worth reading too. A 2025 study in Cochrane Evidence Synthesis and Methods tried Elicit Pro, as it was then, on four published reviews. Its search found 39.5 percent of the included studies on average. The first searches had found 94.5 percent. Elicit has changed since, so this tells you about that version only.",
            }),
            new("difference", "Where the two differ", new[]
            {
                "The difference is what happens after the text is written. Elicit shows you the passage behind a choice and leaves the check to you. TraceableAI gives every citation in its own report a verdict. Code looks for the quote behind each verdict in the paper. A citation that fails is fixed or removed, and the change is kept.",
                "Elicit's numbers come from a test set, measured once. Ours are [counted from every finished review](/citation-numbers) on this server, citation by citation. They show the citations that failed as well as those that passed.",
            }),
            new("choose", "Which to use", new[]
            {
                "Use Elicit for its large index of papers, its data tables, and help with screening inside your team's own process. Use TraceableAI when each claim in the written review must be checked, and the record of every choice must go with it, as in a thesis. The [ten questions](/guides/ten-questions) work for both.",
            }),
            new("checked", "What we read", new[]
            {
                $"On {Compare.Checked} we read Elicit's post of 6 May 2026, [Elicit Systematic Review: Now Built for PRISMA 2020](https://elicit.com/blog/systematic-review-for-prisma-2020), and its [price page](https://elicit.com/pricing). The outside test was [published on 27 September 2025](https://doi.org/10.1002/cesm.70050).",
            }),
        });
}
