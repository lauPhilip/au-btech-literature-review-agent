namespace AuBtechReviewAgent;

/// <summary>
/// TraceableAI and the reading tools Consensus, SciSpace and Scholarcy (issue #629). They help a person read and
/// summarise papers; SciSpace is the one that also claims to run systematic reviews, so the page says what that
/// claim does and does not include, as observed.
/// </summary>
public static class CompareReadingAssistants
{
    public const string Path = Compare.BasePath + "/reading-assistants";

    public static readonly Guides.Page Page = new(
        Path,
        "TraceableAI and reading tools",
        "Compare",
        "TraceableAI next to Consensus, SciSpace and Scholarcy",
        "How TraceableAI compares with Consensus, SciSpace and Scholarcy. They help you find and read papers. TraceableAI runs a review and checks it.",
        $"Consensus, SciSpace and Scholarcy help you find papers, read them faster and keep notes. They are good at that, and TraceableAI does not try to replace them. This page says what each one does and where a review needs more. We read their own pages on {Compare.Checked}.",
        new Guides.Section[]
        {
            new("what", "What these tools are", new[]
            {
                "Consensus is a search engine for research papers. Its About page said it searches 400 million works, and it gave over 10 million users at more than 12,500 institutions. It has a research agent, a library and a citation graph.",
                "SciSpace is a set of research tools around a search of what it says are over 280 million papers. It has agents, chat with a PDF, a writer and a literature review tool. Scholarcy turns a paper, chapter or video into summary cards, and links you to further reading.",
            }),
            new("strengths", "Where they are strong", new[]
            {
                "These tools make reading faster. Consensus is quick at showing what papers say about a question. Scholarcy is good at pulling out the key points, the references and the tables of a paper. SciSpace puts many small tools in one place.",
            }),
            new("difference", "Where the two differ", new[]
            {
                "These tools help a person read. They do not keep a record of which papers were screened out and why, and they do not check the claims in a finished text against its sources. TraceableAI does both, and it writes the method in code from the record.",
                "SciSpace is the one that offers to run systematic literature reviews. On the day we looked, its home page did not mention PRISMA, a protocol or a reporting standard. It also gave two user counts: 1 million in its page summary and 11 million on the page itself.",
            }),
            new("choose", "Which to use", new[]
            {
                "Use these tools to find papers and read them well. Use TraceableAI when you need a review whose every step and every citation can be checked. You can use both: read with one, and run the review with the other.",
            }),
            new("checked", "What we read", new[]
            {
                $"On {Compare.Checked} we read the [Consensus About page](https://consensus.app/home/about-us/), the [SciSpace home page](https://scispace.com/) and the [Scholarcy home page](https://www.scholarcy.com/).",
            }),
        });
}
