namespace AuBtechReviewAgent;

/// <summary>
/// TraceableAI and CoPaper.AI (issue #629): a full-paper co-author, not a review tool. Its claim of a reproducible
/// paper is about its code; the page maps that to the other half of trust, citations that can be checked.
/// </summary>
public static class CompareCoPaper
{
    public const string Path = Compare.BasePath + "/copaper-ai";

    public static readonly Guides.Page Page = new(
        Path,
        "TraceableAI and CoPaper.AI",
        "Compare",
        "TraceableAI and CoPaper.AI",
        "How TraceableAI compares with CoPaper.AI from Stanford. One writes a paper whose code you can rerun. The other writes a review whose citations you can check.",
        $"CoPaper.AI writes a whole paper from your data. TraceableAI writes a review of past work. They do different jobs, but both answer the question of whether you can trust an AI paper. We read CoPaper's home page on {Compare.Checked}.",
        new Guides.Section[]
        {
            new("what", "What CoPaper.AI is", new[]
            {
                "CoPaper.AI comes from Stanford's REAP program. You upload data and set a research question. It runs the analysis, from regressions to causal forests, and writes the paper chapter by chapter. It stops after each chapter for your changes, and gives you a Word file with the full code in Stata, R and EViews.",
                "Its home page promises a paper in about 20 minutes. On the day we looked, it said it had helped with over 3,000 papers at over 200 universities. It names its founder, and a Stanford senior fellow as co-founder.",
            }),
            new("strengths", "Where CoPaper.AI is strong", new[]
            {
                "Its tables can be rerun. Every analysis comes with its code, in three languages, so another person can run it again and get the same numbers. That is a real answer to one half of trust, and it keeps a person in charge at each step.",
            }),
            new("difference", "Where the two differ", new[]
            {
                "The literature review is one of five chapters that CoPaper writes. Its home page does not say how the claims in that chapter are checked. Rerunning code shows the numbers are right. It does not show that a cited paper says what the sentence claims.",
                "TraceableAI does only the review, and checks it. Each citation gets a verdict that rests on a [quote found in the paper](/guides/verify-ai-citations), and the method is written in code from the run's record. Its code is open; CoPaper's home page does not say its code is.",
            }),
            new("choose", "Which to use", new[]
            {
                "Use CoPaper.AI to turn a data set into a draft paper with code you can rerun. Use TraceableAI for the review of past work, with citations you can check. The two could work side by side.",
            }),
            new("checked", "What we read", new[]
            {
                $"On {Compare.Checked} we read [CoPaper's home page](https://www.copaper.ai/landing) in a browser. Its counts start at zero and count up as you scroll, so a reader that does not scroll sees 0.",
            }),
        });
}
