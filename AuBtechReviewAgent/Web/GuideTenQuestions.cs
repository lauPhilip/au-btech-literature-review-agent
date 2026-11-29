namespace AuBtechReviewAgent;

/// <summary>
/// The guide "Ten questions to ask any AI review tool" (issue #632). Each question separates a tool that can be checked
/// from one that asks to be trusted, and each answer links to the place on this site where TraceableAI does it, so the
/// page stays true however other tools change. No tool is named but this one.
/// </summary>
public static class GuideTenQuestions
{
    public const string Path = "/guides/ten-questions";

    public static readonly Guides.Page Page = new(
        Path,
        "Ten questions to ask any AI review tool",
        "Guide",
        "Ten questions to ask any AI review tool",
        "Ten questions that show whether an AI review tool can be checked. They cover citations, quotes, screening, agreement, the audit trail and where it fails.",
        "Many tools now offer to write a literature review for you. Some can be checked and some ask you to trust them. These ten questions tell the two apart. Each one says why it matters and where this tool, TraceableAI, does it, so you can hold us to the same test.",
        new Guides.Section[]
        {
            new("references", "1. Where do the references come from?", new[]
            {
                "A model that writes its own references can invent them. Ask whether every reference is a record that a database returned, or whether the model may add one.",
                "In TraceableAI the model never writes a reference. The list is built in code from the records the [searched databases](/docs/03-search-and-screening#the-sources) returned and screening kept, then looked up again by DOI and checked for retractions.",
            }),
            new("unsupported", "2. What happens when a citation is not supported?", new[]
            {
                "Every tool makes mistakes. What counts is what it does with them. Ask what the tool does when a cited paper does not say what the sentence claims.",
                "Here a second check reads the paper again first. A sentence that still fails is rewritten to say only what the paper says, or the citation is removed. Every change is kept, before and after, and a sentence the check could not confirm is marked with a dagger. The [citation checks](/docs/04-evidence-and-report#the-citation-checks) explain each step.",
            }),
            new("quotes", "3. Does every verdict rest on a quote you can find?", new[]
            {
                "A tool can say a citation is supported. Ask it to show the words in the paper that support it, and whether those words are really there.",
                "Here every verdict needs a word-for-word quote, and code looks for it in the paper's text. A verdict whose quote cannot be found does not count as support. The [glossary](/glossary#group-verdicts) explains each verdict.",
            }),
            new("prompt", "4. Is the screening prompt versioned?", new[]
            {
                "Screening decides which studies are in the review. If its prompt changes quietly, two runs of the same review can differ and no one can say why.",
                "Here the screening prompt has a version number in the code, and the number must go up whenever the prompt changes. A decision made with an older prompt is never reused, and each run records the version of the app it was made with. The [screening page](/docs/03-search-and-screening#screening-one-record) of the developer wiki says how.",
            }),
            new("agreement", "5. Who screens twice, and how is agreement reported?", new[]
            {
                "Good reviews have two people screen each record. Ask whether the tool does the same and whether it tells you how often the two agreed.",
                "Here every record is screened twice by two separate prompts, and a record they disagree on is kept and flagged for a person. The methods give the agreement as [Cohen's kappa](/glossary#kappa), worked out in code. See also [dual screening](/glossary#dual-screening).",
            }),
            new("methods", "6. Who writes the methods section?", new[]
            {
                "The methods section says what was done. If a model writes it, it can describe a method that never ran. Ask who writes it.",
                "Here code writes the methods, the counts and the reference list from the run's own record. The model writes the findings and the discussion, and those are checked. The [model card](/model-card#steps) lists who does each step.",
            }),
            new("flow", "7. Can the flow diagram be rebuilt from the record?", new[]
            {
                "A PRISMA flow diagram shows how many records were found, screened and kept. Ask whether each number comes from a record you can see.",
                "Here the diagram is drawn in code from the run's ledger. Every record found is in it, and every one removed has a reason. The [ledger page](/docs/05-ledger-and-archive#the-run-folder) of the developer wiki lists what each file holds.",
            }),
            new("archive", "8. Can you export the audit trail and check it is unchanged?", new[]
            {
                "A record you cannot take away is a record you have to trust. Ask whether you can download all of it, and whether you can tell if it was changed.",
                "Here every run can be downloaded as one archive with the ledger, the report and the reference files. A manifest holds a fingerprint of each file, and the [verify page](/verify) checks an archive against it. The [archive page](/docs/05-ledger-and-archive#the-downloadable-archive) of the wiki lists the files.",
            }),
            new("numbers", "9. Does the tool publish how its citations fare?", new[]
            {
                "A tool can show its best example. Ask for the numbers over all its runs, and whether they include the citations it got wrong.",
                "Here the [citation numbers](/citation-numbers) give the share of each verdict over every finished review on this server, per quarter, with the partly supported and unsupported shares in plain view. The [metrics page](/metrics) shows them run by run.",
            }),
            new("failures", "10. Does it say where it fails?", new[]
            {
                "Every method has blind spots. A tool that names none has not looked, or is not telling you. Ask for the list.",
                "Here the [model card](/model-card#failures) lists the known failure modes, and the [About page](/about#limits) says what the tool can and cannot do. The code is open on [GitHub](https://github.com/lauPhilip/au-btech-literature-review-agent), so anyone can look for more.",
            }),
        });
}
