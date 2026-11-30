namespace AuBtechReviewAgent;

/// <summary>TraceableAI and ASReview (issue #629): open-source screening with a published method, conceded as such.</summary>
public static class CompareAsReview
{
    public const string Path = Compare.BasePath + "/asreview";

    public static readonly Guides.Page Page = new(
        Path,
        "TraceableAI and ASReview",
        "Compare",
        "TraceableAI and ASReview",
        "How TraceableAI compares with ASReview. One helps you screen faster. The other runs the whole review and checks its own text.",
        $"ASReview comes from Utrecht University. It is open source, and its method is published in [Nature Machine Intelligence](https://doi.org/10.1038/s42256-020-00287-7). This page says what it does, where it is ahead, and how TraceableAI differs. We read its home page on {Compare.Checked}.",
        new Guides.Section[]
        {
            new("what", "What ASReview is", new[]
            {
                "ASReview helps you screen titles and abstracts. As you mark records, it learns and puts the ones most likely to matter first, so you read fewer that do not. It also has tools to test how well a model would have screened a past review.",
                "On the day we looked, it gave more than 903,000 installs, over 150 organisations and over 1,000 stars on GitHub. It named a grant of 1.5 million euros from the Dutch research council. Its team holds a stand-up every week.",
            }),
            new("strengths", "Where ASReview is strong", new[]
            {
                "ASReview is the best tested speed-up in this set. Its code is open, so anyone can read it, as with TraceableAI. Its claims are modest and its community is active. It says it uses no tracking cookies and leaves you in control of your data, which is a standard worth matching.",
            }),
            new("difference", "Where the two differ", new[]
            {
                "ASReview speeds up one step: screening. You still make every choice, and it does not pull out data, write text or check claims. TraceableAI runs the whole review and then [checks each citation](/guides/verify-ai-citations) in the text it wrote.",
                "So the two hardly compete. Both keep a record you can check. ASReview leaves the work with you, and TraceableAI does the work and keeps the receipts.",
            }),
            new("choose", "Which to use", new[]
            {
                "Use ASReview when you want to screen a large set yourself, with a method you can cite. Use TraceableAI when you want the whole review drafted, with a verdict on every citation and a [PRISMA flow diagram](/glossary#prisma) built from the record.",
            }),
            new("checked", "What we read", new[]
            {
                $"On {Compare.Checked} we read [ASReview's home page](https://asreview.nl/). The numbers above are the ones it gave that day.",
            }),
        });
}
