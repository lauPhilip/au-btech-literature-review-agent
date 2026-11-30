namespace AuBtechReviewAgent;

/// <summary>
/// The overview at /compare (issue #629): the two kinds of tool, the one question that joins them, and a table of every
/// tool compared (drawn by ComparePage from <see cref="Compare.Tools"/>, after the section "map").
/// </summary>
public static class CompareOverview
{
    public const string Path = Compare.BasePath;

    /// <summary>The section the table of tools follows.</summary>
    public const string MapId = "map";

    public static readonly Guides.Page Page = new(
        Path,
        "How TraceableAI compares",
        "Compare",
        "How TraceableAI compares with other AI research tools",
        "An honest look at TraceableAI next to Elicit, Rayyan, ASReview, STORM, the deep research modes and the reading tools. Each page says where the other tool is strong.",
        $"Many AI tools help with research. They do not all do the same job, and none of them is best at everything. These pages put TraceableAI next to the tools people ask us about. Each one says what the other tool does, where it is ahead, and where TraceableAI differs. The facts about other tools come from their own pages, read on {Compare.Checked}.",
        new Guides.Section[]
        {
            new("question", "One question for every tool", new[]
            {
                "Some tools help you do a review yourself. Others write a report or a whole paper for you. We judge them all by one question: what happens to a claim the tool cannot back up?",
                "A chatbot leaves it in the text. A screening tool never writes a claim, so the question does not come up. TraceableAI checks every citation in its own report against the paper it cites. A citation that fails is fixed or taken out, and the change is kept on file.",
            }),
            new(MapId, "Where each tool sits", new[]
            {
                "Picture two lines. One is how much of the review the tool does by itself. The other is how much of its work you can check against the papers. The table puts each tool in its corner and links to its page.",
            }),
            new("fair", "How we keep it fair", new[]
            {
                "We wrote down only what we saw on each tool's own pages, or in a study we link to, and we give the day we looked. Tools change fast, so a page can go out of date. If you find a fault, please [open an issue](https://github.com/lauPhilip/au-btech-literature-review-agent/issues) and we will fix it.",
                "TraceableAI is not the right tool for every job. Each page says when another tool is the better choice. To test any tool, ours included, use the [ten questions](/guides/ten-questions).",
            }),
        });
}
