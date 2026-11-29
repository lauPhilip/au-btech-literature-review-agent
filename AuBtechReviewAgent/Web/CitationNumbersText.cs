namespace AuBtechReviewAgent;

/// <summary>
/// The words of /citation-numbers (issue #620). The figures themselves are computed by <see cref="CitationNumbers"/>
/// when the page is asked for; the page draws them at the end of the sections named here (Components/Pages/CitationNumbersPage.razor).
/// </summary>
public static class CitationNumbersText
{
    public const string Path = "/citation-numbers";

    /// <summary>The sections the page fills with figures, by id.</summary>
    public const string TotalId = "total", QuartersId = "quarters", ModelsId = "models";

    public const string Empty =
        "No systematic review has finished on this server yet, so there are no numbers to show. They appear here as soon as one has.";

    public static readonly Guides.Page Page = new(
        Path,
        "The tool's citation numbers",
        "Numbers",
        "How TraceableAI's citations fare",
        "How the citations of every review this tool has finished here fared. See the share that was supported, partly supported or not supported, per quarter and in total.",
        "A tool that checks citations should say how often its own hold up. These are the verdicts of every citation in every finished systematic review on this server. They are counted in code each time the page opens, from the record each run leaves. No model writes any of it.",
        new Guides.Section[]
        {
            new(TotalId, "All runs", new[]
            {
                "Each citation in a finished review has one verdict. The shares below are of all those citations, the weak ones included.",
            }),
            new(QuartersId, "Per quarter", new[]
            {
                "The same verdicts by the quarter in which each review finished, newest first. A change between quarters can come from a new version of the tool, a new model or different topics.",
            }),
            new(ModelsId, "Models used", new[]
            {
                "The language model each review was run with. The [model card](/model-card) says which steps the model does.",
            }),
            new("read", "How to read the numbers", new[]
            {
                "Supported means the quote from the source states the claim. Partly supported means the core is there but the sentence adds something the source does not say. That share is shown on its own on purpose, because it is where text goes beyond its sources. Not supported means the source says something else.",
                "Two verdicts are not a judgement of the claim. Not enough evidence means only the abstract could be read, and it does not mention the point. Could not be confirmed means the quote behind a verdict was not found in the text, so the verdict does not count. The [glossary](/glossary#group-verdicts) explains each one.",
                "Citations that the repair removed because no source backed them are not in the shares, since they are no longer in the text. They are counted under the table.",
            }),
            new("how", "Where the numbers come from", new[]
            {
                "When a review finishes, the tool writes one line of figures about it: its verdict counts, how many studies it included and the model it used. The line holds no research question and no text from any paper. This page adds up those lines. Only systematic reviews are counted.",
                "The [metrics page](/metrics) shows the same lines run by run, with more figures. For what the verdicts mean for trust, see [what a traceable literature review is](/traceable-literature-review).",
            }),
        });
}
