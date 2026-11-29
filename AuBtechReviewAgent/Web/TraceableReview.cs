namespace AuBtechReviewAgent;

/// <summary>
/// The page that defines a traceable literature review (issue #630): the problem, the definition and the standard,
/// with the checks a review must pass as this tool runs them. It links to the start page and to the site's own
/// citation numbers as the evidence. Written in code, like the guides (Web/Guide.cs).
/// </summary>
public static class TraceableReview
{
    public const string Path = "/traceable-literature-review";

    public static readonly Guides.Page Page = new(
        Path,
        "What a traceable literature review is",
        "Concept",
        "What is a traceable literature review?",
        "A traceable literature review is one in which every claim can be traced to a word-for-word quote in the source it cites. This page gives the problem, the definition and the checks such a review must pass.",
        "A traceable literature review is one in which every cited claim leads to the exact words in the source that support it. Anyone can follow the trail from a sentence to its quote, and from the review's numbers to the record of how they were found.",
        new Guides.Section[]
        {
            new("problem", "The problem", new[]
            {
                "Literature reviews are now often written with help from a language model. The text reads well, but its citations can be wrong in three ways. A reference can be made up. A real reference can be cited for a claim it never makes. Or the claim can be stretched: a number, a cause or a wider scope is added that the source does not state.",
                "A reader cannot see any of this. The citation looks the same whether it is right or wrong. To find out, the reader has to open every source and read it, which is the very work the review was meant to save.",
            }),
            new("definition", "The definition", new[]
            {
                "In a traceable review, every cited sentence carries the quote that supports it, taken word for word from the source. The quote is checked in code against the source's text, so it is really there. A verdict says how well the quote supports the sentence, and a sentence that is not supported says so.",
                "The same holds for the review's method. The numbers of records found, screened and included, and the reasons for each removal, come from a record of the run, not from a model's account of it. So a reader can check the claims and the method without trusting the tool.",
            }),
            new("standard", "The standard", new[]
            {
                "A review is traceable when it passes five checks. First, every reference is a record a database returned; no model writes one. Second, every cited sentence has a verdict, and a verdict counts as support only with a quote found word for word in the source.",
                "Third, a citation that fails is never hidden. It is rewritten to say what the source says, removed, or marked, and each change is kept with the text before and after. Fourth, the methods, the counts, the flow diagram and the reference list are written in code from the run's record.",
                "Fifth, every decision is on file and can be taken away. The record can be downloaded with a fingerprint of each file, so anyone can check that nothing was changed later.",
            }),
            new("tool", "How TraceableAI meets it", new[]
            {
                "[TraceableAI](/) runs these five checks on every systematic review it writes. The [model card](/model-card#steps) says which steps code does and which the model does. The [example reports](/gallery) show finished reviews with every verdict and quote, and the [verify page](/verify) checks a downloaded record.",
                "The tool also publishes how its citations fare over all its runs, the weak results included. The [citation numbers](/citation-numbers) give the shares of each verdict, computed from the runs on this server.",
            }),
            new("limits", "What traceable does not mean", new[]
            {
                "Traceable is not the same as correct. A check by a model can still misjudge whether a quote supports a sentence, and a review can miss studies its search never found. What traceability gives you is the means to see such faults, sentence by sentence, instead of taking the text on trust.",
                "To check citations by hand, with any tool or none, see [how to verify AI citations](/guides/verify-ai-citations). To judge a tool, see [ten questions to ask any AI review tool](/guides/ten-questions).",
            }),
        });
}
