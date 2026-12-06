# Start here

TraceableAI writes literature reviews with the help of a language model, and it keeps the receipts. You give it a research question and the rules for which studies count. It searches open scholarly databases, decides which studies fit, reads them, and writes a review paper. Then it checks every citation in that paper against the words of the study it cites.

The difference from asking a chatbot is the checking. A chatbot gives you fluent text, and its citations are often wrong or invented. TraceableAI shows you, for each cited sentence, the passage in the paper that supports it. When it cannot find one, it says so plainly. Every decision it made along the way is saved, so anyone can follow a claim back to its source.

The tool comes from the Department of Business Development and Technology (BTECH) at Aarhus University. It is open source, and you can try it at [au-btech-literature-review-agent.dk](https://au-btech-literature-review-agent.dk). It has one module for each kind of review. The systematic review, which follows the PRISMA 2020 reporting guideline, is live. A multivocal review, which also reads grey literature such as reports and blog posts (Garousi et al., 2019), is being built and is not yet switched on on the live site.

## What a run produces

Every review is called a run, and each run leaves three things behind. The paper is what most people read. The archive and the ledger are what make the paper checkable.

| What | What it is | Who it is for |
|---|---|---|
| The paper | The finished review: on the report page, where each citation number is coloured by what the check found, and as `main.tex`, a LaTeX manuscript ready to compile, with BibTeX and RIS files of the references | Everyone who reads the review |
| The archive | One zip file with the paper, the protocol, every database answer as it came back, the open-access full texts, every model call and every audit file. A manifest holds a SHA-256 fingerprint of each file, so the site's `/verify` page can show that nothing was changed after the run | A reviewer, an editor or anyone who wants to check the work |
| The ledger | The run's record of every decision: which records were found, which were removed and why, both screening decisions for each record with their reasons, and the result of each citation check. It is the file `transparent-process.json` in the archive | Anyone who wants to know why a study is in or out |

The run also checks its own finished paper, in code and without the model, and shows the result as a table under the report. That self-check is described below. Across runs, the site's Metrics page tracks citation quality, coverage and cost, so you can see whether a new version of the tool actually helped.

## How a review runs

The pipeline below is the whole review at a glance. Each box is a step the run page shows while it works. The [review pipeline page](02-review-pipeline.md) follows the same steps in detail, with the code behind each one.

```mermaid
flowchart LR
    Q["Your question<br/>and criteria"] --> P["Protocol<br/>written before any search"]
    P --> S["Search<br/>open databases"]
    S --> SC["Screening<br/>each record twice"]
    SC --> E["Full text,<br/>extraction and appraisal"]
    E --> T["Themes<br/>one cited section each"]
    T --> C["Citation check<br/>and repair"]
    C --> R["Paper, archive<br/>and ledger"]
```

The protocol is written and fingerprinted before anything is searched, so its time stamp comes before every result. Screening runs twice, with two independent prompts, and the agreement between them is reported as Cohen's kappa. The full texts are legal open-access copies only. The findings are grouped into themes, and each theme gets its own cited section. The themes can be assigned twice as well, with their own kappa. Every coded study is placed in a theme, or left out with a reason on file. Last, every citation is checked, weak ones are rewritten from the evidence or removed, and the result is saved.

## What a reader of the paper can trust

A paper written by TraceableAI is not trusted because a model wrote it carefully. It is trusted where code has checked it. Four rules hold for every run, and they are tested in code on every change.

First, **a citation verdict needs a quote.** Each cited sentence is compared with the paper it cites. The verdict (supported, partly supported or not supported) only counts when its supporting quote is found word for word in that paper. A sentence that claims more than its source is rewritten to fit the quote and checked again. A citation the source does not back at all is removed. Every change is kept in `citation-audit.json`. The details are on [the citation checks page](16-citation-checks.md).

Second, **the method is written by code, not by the model.** The methods section, the counts, the PRISMA flow diagram and the reference list are built from what the run actually did. They cannot describe a database that was not searched or a step that did not happen.

Third, **every decision is on file.** Every screening decision with its reasoning, every model call and every check is saved in the ledger and the archive, as described on [the ledger and archive page](05-ledger-and-archive.md).

Fourth, **text from papers is treated as data.** Text from a paper is marked as data before the model sees it, and the model is told never to follow instructions found in it. The model's answers are checked against a fixed shape in code before they are used.

The diagram below shows the path a careful reader can take from a sentence back to its source.

```mermaid
flowchart LR
    A["A sentence<br/>in the paper"] --> B["Its citation number<br/>and colour"]
    B --> C["The verdict and<br/>the verbatim quote"]
    C --> D["The study's full text<br/>in the archive"]
    D --> E["The screening decision<br/>in the ledger"]
```

## What a reader should still check

The checks make errors findable. They do not make them impossible. TraceableAI is a co-pilot for a human reviewer, not a replacement. Before you rely on a paper it wrote, keep these limits in mind.

| Limit | Why it matters |
|---|---|
| The citation check is itself a model's judgement | It reads excerpts of the paper. The quote is checked in code, but whether the quote really supports the sentence is the model's reading |
| Some studies have no open-access full text | Then the check sees only the abstract. Such citations are marked "not enough text to check", not as errors |
| Orange and red stay visible on purpose | A citation that is still only partly supported after repair is left orange, so you know where to look |
| References come from database records | They are only as good as what the database returned |
| The two screenings use the same model | Their agreement is an upper bound on what two human reviewers would reach |
| Extraction and quality appraisal are a model's reading | The quotes are checked in code; the judgement is not |
| Steering attempts are made visible, not impossible | A paper written to steer the model is flagged, but a clever one could get through |

These limits are set out in full on the setup page, under [what the checks do and do not catch](08-setup-and-configuration.md#what-the-checks-do-and-do-not-catch). The best habit is simple: follow a sample of claims from the paper back through the citation check and the ledger to the source texts.

The self-check helps with this. It reads the finished paper for what an editor notices first: numbers attached to the wrong count, a research question with no answer, a missing discussion, a figure repeated in every section, a study included but never cited, and citations still not supported. It gives each check a pass, a note or a fault, with the evidence. A fault does not change the paper; it is shown beside it, so you see it before you trust the text. The thirteen checks are listed on [the paper and LaTeX page](15-paper-and-latex.md#the-self-check-of-a-finished-paper).

## Where to go next

The rest of the wiki is written for people who change the code, and most pages name the files and methods they describe. You do not need all of it. Pick the row that fits you.

| You are | Read next |
|---|---|
| A researcher who wants to run a review | Try the [live site](https://au-btech-literature-review-agent.dk), or run it yourself with [setup and configuration](08-setup-and-configuration.md). Then read [what the checks do and do not catch](08-setup-and-configuration.md#what-the-checks-do-and-do-not-catch) before you use a result |
| A reader or reviewer of a paper the tool wrote | The two sections above, then [the citation checks](16-citation-checks.md), [how the answers and the conclusion are held to the evidence](18-discussion-and-answers.md), [the downloadable archive](05-ledger-and-archive.md#the-downloadable-archive) and [the self-check](15-paper-and-latex.md#the-self-check-of-a-finished-paper) |
| A manager, student or other non-technical reader | This page is enough to explain the tool. [Compliance](11-compliance.md) says how every report states that it was written with AI, and [accessibility](13-accessibility.md) what the site does for every user |
| A software developer or engineer | [System overview](01-system-overview.md), then [the review pipeline](02-review-pipeline.md), then the page for the part you change. [Extending and testing](07-extending-and-testing.md) has the tests and rules, and `AGENTS.md` and `ARCHITECTURE.md` at the root of the repository have the map of the code |
| Building another tool on top of it | [The API and the MCP server](09-api-and-mcp.md) |
| Running it for others | [Operations and deployment](17-operations-and-deployment.md), [the web app](06-web-app-and-operations.md) and [limits against overload and abuse](10-limits-and-abuse.md) |

The full list of pages, each with one line on what it covers, is on [the wiki's front page](README.md).

## Running a review on the site

Press **Start a review** on the front page, or **New review** in the top bar. Write what the review should find out and your search words in the one box. Set the years, databases and criteria in the panel beside it, or press **Try an example**. Then press **Start review**.

The page then shows the seven steps, from the protocol to the citation check, as they run. You can close it and come back, and **Cancel review** stops it if you change your mind. A review of a few dozen papers takes a few minutes. When it is done, **Open the report** shows it as one long page, with each citation coloured by what the check found. Click a citation number to see its verdict, the quote from the paper and where in the paper it is. The switch in the top bar turns on the dark theme.
