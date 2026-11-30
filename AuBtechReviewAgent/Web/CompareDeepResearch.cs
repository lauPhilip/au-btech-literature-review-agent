namespace AuBtechReviewAgent;

/// <summary>
/// TraceableAI and the deep research modes of ChatGPT, Gemini, Claude and Perplexity (issue #629): one page, because
/// they share the same gap. The page starts from what most readers have tried, and concedes breadth and speed.
/// </summary>
public static class CompareDeepResearch
{
    public const string Path = Compare.BasePath + "/deep-research";

    public static readonly Guides.Page Page = new(
        Path,
        "TraceableAI and deep research",
        "Compare",
        "TraceableAI and deep research in ChatGPT, Gemini, Claude and Perplexity",
        "How TraceableAI compares with deep research in ChatGPT, Gemini, Claude and Perplexity. They write fast reports with links. TraceableAI keeps a method you can check.",
        $"Most people have tried a deep research mode in a chat app. You ask a question, and a few minutes later you get a long report with links. This page says what these modes do well, and why their reports cannot stand as a review. We read each maker's own pages on {Compare.Checked}.",
        new Guides.Section[]
        {
            new("what", "What deep research is", new[]
            {
                "Each of these modes plans a search, reads many web pages, and writes a report with citations. OpenAI says its mode takes 5 to 30 minutes and draws on hundreds of sources. Since February 2026 it can also use connected apps and keep its searches to sites you trust.",
                "Google released Deep Research Max on Gemini 3.1 Pro in April 2026. Claude's Research mode runs several searches side by side, then passes the report to a step that places each citation. Perplexity says its mode does in a few minutes what would take an expert many hours.",
            }),
            new("strengths", "Where deep research is strong", new[]
            {
                "These modes are broad and fast, and they are easy to use. They read far more pages than a person could in the same time. For a general question, asked by one person who wants a quick picture, they may be all you need.",
            }),
            new("difference", "Where the two differ", new[]
            {
                "Their citations are links. You still have to open each one and check that it says what the sentence claims. There is no protocol, no record of which sources were left out and why, and no PRISMA count. Ask the same question twice and you may get a different set of sources.",
                "That is the gap a thesis cannot cross. A deep research report cannot sit in a methods section, because there is no method on file to describe. TraceableAI writes its method, its counts and its flow diagram in code from the run's record. Then it gives every citation a [verdict you can check](/guides/verify-ai-citations).",
            }),
            new("choose", "Which to use", new[]
            {
                "Deep research is for questions. TraceableAI is for evidence. Use a deep research mode to learn a field or test an idea. Use TraceableAI when the result must hold up as a review that someone else can check.",
            }),
            new("checked", "What we read", new[]
            {
                $"On {Compare.Checked} we read four pages. They were OpenAI's [deep research page](https://openai.com/index/introducing-deep-research/), Google's [post on its new agents](https://blog.google/innovation-and-ai/models-and-research/gemini-models/next-generation-gemini-deep-research/), Anthropic's [post on how Claude does research](https://www.anthropic.com/engineering/multi-agent-research-system), and Perplexity's [launch post](https://www.perplexity.ai/hub/blog/introducing-perplexity-deep-research).",
            }),
        });
}
