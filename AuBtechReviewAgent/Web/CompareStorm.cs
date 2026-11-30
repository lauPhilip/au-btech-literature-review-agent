namespace AuBtechReviewAgent;

/// <summary>TraceableAI and STORM (issue #629): Stanford's open, peer-reviewed article writer, and its own stated limit.</summary>
public static class CompareStorm
{
    public const string Path = Compare.BasePath + "/storm";

    public static readonly Guides.Page Page = new(
        Path,
        "TraceableAI and STORM",
        "Compare",
        "TraceableAI and STORM",
        "How TraceableAI compares with STORM from Stanford. STORM writes an article with links. TraceableAI checks each citation it writes.",
        $"STORM comes from a research group at Stanford. It writes a long article on a topic, with citations, in the style of Wikipedia. Like TraceableAI it is open source and has been written up in papers. We read its code page on {Compare.Checked}.",
        new Guides.Section[]
        {
            new("what", "What STORM is", new[]
            {
                "STORM works in two stages. First it searches the web, gathers sources and makes an outline. Then it writes the article from that outline and those sources. Co-STORM lets a person join in, as the tool's agents talk the topic through, and keeps a mind map of what it found.",
                "On the day we looked, the code had about 31,800 stars on GitHub, under the MIT licence. STORM was presented at NAACL 2024, and Co-STORM at EMNLP 2024.",
            }),
            new("strengths", "Where STORM is strong", new[]
            {
                "STORM is open, tested in peer-reviewed papers, and widely used. It is good at the first stage of writing: finding what to cover and how to order it. It is also honest about its limits. Its page says it cannot yet produce articles ready to publish, and that they often need many edits.",
            }),
            new("difference", "Where the two differ", new[]
            {
                "STORM searches the open web and cites what it found. Its page does not say how a citation is matched to the claim it backs. TraceableAI searches scholarly databases, screens each record twice, and then gives every citation a verdict that rests on a [quote found in the paper](/guides/verify-ai-citations). A citation that fails is fixed or removed.",
                "STORM has no protocol, no screening record and no flow diagram. Those are what a thesis needs in its methods. TraceableAI writes them in code from the run's record.",
            }),
            new("choose", "Which to use", new[]
            {
                "Use STORM to learn a new topic fast, or to plan what an article should cover. Use TraceableAI when the result must stand as a review, with a method someone can check.",
            }),
            new("checked", "What we read", new[]
            {
                $"On {Compare.Checked} we read [STORM's page on GitHub](https://github.com/stanford-oval/storm). Its web demo showed only a terms page to our reader, so we did not use it.",
            }),
        });
}
