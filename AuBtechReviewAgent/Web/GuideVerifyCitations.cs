namespace AuBtechReviewAgent;

/// <summary>
/// The guide "How to verify AI citations" (issue #631): what to check by hand in any AI-written text, why it is slow,
/// and how automation can do each check. It is written to be useful without this tool, like a methods handbook: no
/// claims of being best and no comparison with other tools. The page ends with the same checks on one gallery review,
/// drawn in code from that review's stored figures (Components/Pages/GuidePage.razor).
/// </summary>
public static class GuideVerifyCitations
{
    public const string Path = "/guides/verify-ai-citations";

    /// <summary>The id of the section the page fills in with one gallery review.</summary>
    public const string ExampleId = "example";

    public static readonly Guides.Page Page = new(
        Path,
        "How to verify AI citations",
        "Guide",
        "How to verify AI citations",
        "Three checks that tell whether a citation in AI-written text can be trusted, how to do each one by hand, why it takes time, and how software can do it for you.",
        "A citation makes a promise: this source exists, and it says what the sentence claims. Text written by a language model often breaks that promise. This guide gives three checks you can do with any tool, or with none.",
        new Guides.Section[]
        {
            new("why", "Why the checks matter", new[]
            {
                "A language model writes text that sounds right. It does not look things up unless it is built to. So it can cite a paper that does not exist. It can also cite a real paper for a claim the paper never makes.",
                "The second fault is harder to see. The reference looks fine. The author, the year and the journal are all real. Only the claim is wrong, and you see that only when you read the paper.",
                "So a citation needs three checks. Does the source exist? Does it say what the sentence claims? And is the passage that proves it really in the text? Each check catches a fault the others miss.",
            }),
            new("exists", "Check 1: the source exists", new[]
            {
                "Start with the reference itself. Look up the DOI if there is one. A DOI that does not resolve, or that leads to a different paper, is a red flag. Without a DOI, search for the exact title in a library database or in Google Scholar.",
                "Then compare the details. The authors, the year and the venue should match what the database says. A real title with the wrong authors is a common sign of a made-up reference. So is a journal that never published that volume.",
                "Also check that the paper has not been withdrawn. Publishers mark a retracted paper with a notice, and the Retraction Watch database lists them. A retracted study should not carry a claim.",
            }),
            new("claim", "Check 2: the source says what is claimed", new[]
            {
                "Now read the sentence that cites the source. Find the one claim it makes about that source. Then open the paper and look for the passage that states it.",
                "Be strict about the details. A sentence can get the main point right and add something the paper does not say: a number, a cause, a wider scope or a comparison. Then the citation is only partly supported. The added part needs another source, or it should go.",
                "Note when you cannot tell. If you could read only the abstract, its silence on a point is no proof against it. Mark such a citation as not yet checked, not as wrong.",
            }),
            new("quote", "Check 3: the quote is in the text", new[]
            {
                "A judgement that a source supports a claim is only as good as the passage behind it. So write down the exact words that support it, and check that they are in the paper as written.",
                "This matters most when someone else did the reading, a person or a model. A summary of a paper can drift from the paper. A quote either is in the text or it is not, and anyone can check it in seconds.",
            }),
            new("slow", "Why checking by hand is slow", new[]
            {
                "A review of thirty studies can have well over a hundred citations. Each one needs the paper found, opened and searched. Many papers are behind a paywall, so you need library access too. Ten minutes a citation is a fair guess, which makes a day or more for one review.",
                "The work is also easy to do badly. After an hour, it is tempting to skim. A citation that looks fine gets waved through. That is why the checks should leave a record: the passage you found, or a note that you found none.",
            }),
            new("automation", "How software can do each check", new[]
            {
                "Software can take over most of this, if it keeps to the same three checks. For the first, it should never let a model write a reference at all. The references should come from the records a database returned, looked up again by their DOI, and checked for retraction notices.",
                "For the second, a model can read the cited passages and judge each sentence. But its judgement must come with the quote it rests on. A verdict without a quote should not count.",
                "For the third, code can look for the quote in the paper's text. It may ignore case, spaces and punctuation, but not one changed word. A quote that cannot be found turns the verdict into \"could not be confirmed\", whatever the model said.",
                "Last, the software should keep every verdict with its quote, so you can check any of them. In TraceableAI this is the [citation check](/docs/04-evidence-and-report#the-citation-checks), and the [model card](/model-card#steps) says which steps code does and which the model does. The [glossary](/glossary#group-verdicts) explains each verdict.",
            }),
            new("limits", "What the checks cannot tell you", new[]
            {
                "The three checks tell you that each citation is honest. They do not tell you that the review found the right studies. That depends on the search and the screening. Nor do they tell you that a study is any good. That is what quality appraisal is for.",
                "So treat a clean citation check as one part of trust, not all of it. The [model card](/model-card#failures) lists the faults this tool's checks do not catch.",
            }),
            new(ExampleId, "The checks on one example review", System.Array.Empty<string>()),
        });
}
