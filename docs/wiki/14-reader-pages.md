# 14. Pages for readers: guides, the definition, the numbers, the comparisons and the gallery

A researcher who has never heard of TraceableAI does not search for a feature. They search for an answer: how to check AI citations, or what to ask of an AI review tool. A few reader pages give those answers honestly, in the tone of the glossary, and link to where this tool does what they describe. This page explains how those pages are built and the rules they keep.

## The rule: written in code, never by a model

Every word on these pages is written in the repository, as the glossary is. No model writes any of it at run time. No text from a run reaches it, except figures counted in code. The text is held as data in classes under `Web/`, so a test can read every paragraph without starting a browser.

| Address | Class |
|---|---|
| `/guides/verify-ai-citations` | `Web/GuideVerifyCitations.cs`, with `Web/GuideExample.cs` |
| `/guides/ten-questions` | `Web/GuideTenQuestions.cs` |
| `/traceable-literature-review` | `Web/TraceableReview.cs` |
| `/citation-numbers` | `Web/CitationNumbersText.cs` for the words, `Web/CitationNumbers.cs` for the figures |

`Web/Guides.cs` holds the shape the pages share (`Guides.Page` and `Guides.Section`). It lists all four in `Guides.All`: the definition, the two guides, then the numbers.

A paragraph may hold a link, written as in Markdown: the words in square brackets, followed by the address in round brackets. `Guides.Parts` splits the paragraph into text and links. Only an address on this site, or an `https` address, is read as a link, so a `javascript:` or `http:` address stays text. The page renders every part as text. Nothing in a paragraph is ever read as markup.

## How a guide is drawn

`Components/Pages/GuidePage.razor` answers `/guides/{slug}` and finds the guide with `Guides.Find`. Any other slug answers 404, and `Find` never returns a page outside `/guides`. The definition and the numbers have pages of their own, `TraceableReviewPage.razor` and `CitationNumbersPage.razor`.

All of them use the shared `DocPage` template, so a guide looks like the trust pages and lists its sections in the side list. `DocPage` lists the four pages under their own heading, Guides, below the trust pages (`DocPage.GuidePages`). `Components/Layout/GuideBody.razor` draws the sections, one `h2` each, and lets the page add content at the end of a section by its id. The page is rendered once on the server, with no live connection.

**Verifying AI citations.** This guide is written to be useful with any tool, or with none, as a methods handbook is. It makes no claim to be best and has no comparison table. Its last section shows the three checks as they went for one review in the gallery. `GuideExample.Pick` takes the most recently changed systematic review whose verdicts were recorded. `GuideExample.Paragraphs` writes the counts from the figures stored with it. A review whose card is switched off, and a multivocal review, stay out, as on `/gallery`. The review's title is shown as text in its own link and is never part of a paragraph, so a title can never be read as a link. When the gallery has no such review, the section says so plainly (`GuideExample.Empty`).

**Ten questions.** Each question says why it matters, then where this tool does it, with a link. No other tool is named, so the page stays true however other tools change.

## The definition

`/traceable-literature-review` names the kind of review the tool makes. It gives the problem (citations that are made up, mismatched or stretched), the definition (every cited claim leads to a word-for-word quote, checked in code) and the standard: five checks a review must pass, as this tool runs them. It links to the start page, the gallery and the numbers page as evidence. It says plainly that traceable does not mean correct.

## The citation numbers

`/citation-numbers` shows how the tool's own citations fare. `CitationNumbers.From` adds up the lines of the metrics store (`RunMetricsStore.ReadAll`, systematic runs only) each time the page is asked for. So the page is always as fresh as the store, and no file is kept for it.

It counts the final verdicts (`RunMetrics.CitationsFinal`), meaning the text as the reader gets it. The counts are shown in total, per quarter of completion (newest first) and by model, with the runs and the studies included.

| Rule | Why |
|---|---|
| A multivocal line is never counted, even if one reaches the store | That module is in preview |
| The partly supported row is always shown, even at zero | It is where text goes beyond its sources |
| Citations the repair removed are not in the shares, but are counted under the table | They are no longer in the text |
| A share is a whole percentage, and a count above zero is never shown as 0% (`CitationNumbers.Percent`) | A small number must not look like none |
| A line whose time cannot be read counts in the total but in no quarter | It cannot be placed in time |
| With no runs, the page says so in one plain sentence (`CitationNumbersText.Empty`) | A row of zeros would look like a result |

`CitationNumbersTests` checks the sums on fixture lines written as the store writes them. `ReaderPagesTests` checks the page drawn from such a file.

## The comparisons

`/compare` and the seven pages under it set TraceableAI next to the other tools a researcher weighs.

| Page | Tools |
|---|---|
| One page each | Elicit, Rayyan, ASReview, STORM, CoPaper.AI |
| Deep research modes, on one page | ChatGPT, Gemini, Claude and Perplexity |
| Reading tools, on one page | Consensus, SciSpace and Scholarcy |

Each is a `Guides.Page` in its own `Web/Compare*.cs` file, listed in `Compare.Pages`. `Components/Pages/ComparePage.razor` answers `/compare` and `/compare/{slug}` through `Compare.Find`. The overview's section "map" ends with a table of every tool, what it gives you and where it sits on the chart of autonomy and traceability (`Compare.Tools`). `DocPage` lists the comparisons under their own heading, Compare, below the guides (`DocPage.ComparePages`).

A page says only what was seen on the other tool's own pages, or in a study it links to. It gives the day the facts were read (`Compare.Checked`). It states the other tool's strengths openly, names one honest difference, and says when the other tool is the better choice. The answer to a published benchmark, such as Elicit's, is this site's own [citation numbers](#the-citation-numbers), not a counter-claim.

When the facts are read again, change `Compare.Checked` and every fact that moved, in the same commit. `CompareTests` checks that every page is routed, listed and dated. It checks that every link on this site resolves, that every other link is https, and that the overview's table links to every comparison.

## Gallery reports as topic pages

A gallery report answers one research question, so its page is titled for that question. On `/gallery/{id}` and `/gallery/{id}/v/{n}`, the page's title and its one `h1` are the review's first research question, on one line (`GalleryTopic.Heading`). When the run had none, they are the report's title. The report's own title then follows as "Report: …", and inside the report as a second-level heading (`ArticleFront.UnderPageHeading`, and `SpecMatrixHeader` when the report is drawn from a gallery copy).

Above the report, `Components/Gallery/GalleryTopicHeader.razor` shows a short summary: the PRISMA counts (records found, duplicates removed, records screened, studies included), the verdict bar and the themes. `GalleryTopic.Read` takes all of it from the version's copied files.

| Part | Source |
|---|---|
| Counts and themes | The ledger (`transparent-process.json`) |
| Verdicts | The citation audit with the reader's edits, as the report counts them (`VerdictTally.ForRun`) |

A theme is its name, the number of included studies it rests on, and the first sentence of its codebook description, cut at a word near 200 characters. No model writes anything when the page is drawn. Without a readable ledger, the page shows the entry's own two counts and no themes.

Its ScholarlyArticle data (`GalleryStructuredData`) has the question as `name` and the card's themes as `keywords`. A withdrawn or hidden entry, and a multivocal entry, still answer 404, as `GalleryPagesTests` requires.

In CI, `CtaSeedTests` adds the seeded systematic run to the app's gallery when `CTA_SEED_GALLERY` names the folder, and writes the entry id to the seeded keys. The fit check then photographs that gallery page with the pages of `FIT_PAGES`.

## What a new page of this kind needs

A new page needs the same decisions as any public page (the rule is on [page 17](17-operations-and-deployment.md#machine-readable-surfaces-robotstxt-llmstxt-and-the-doi)).

| Where | What the guides do |
|---|---|
| Sitemap | Listed (`SiteSeo.IndexedPages`) |
| robots.txt | No rule needed, because they are for readers |
| llms.txt | Listed under Guides (`LlmsTxt.Build`), in the order of `Guides.All` |
| Accessibility check in CI | Opened in light and dark (`A11Y_PAGES` and `A11Y_DARK_PAGES` in `ci.yml`) |
| Fit check | Photographed when named in `FIT_PAGES`; the pictures are printed in the job log between `FIT-SHOT` markers, so a pull request can show a new page where it is reviewed |

`GuidePagesTests`, `ReaderPagesTests` and `CompareTests` hold the pages to this. Each guide is routed and is in the sitemap and llms.txt. Every link on it answers 200, and the part after `#` exists on the page it points to. Every paragraph scores at least 60 on `ReadingEase`, the same bar as the release notes and the API page. The example section is tested with an empty gallery and with one review, including a title written to look like markup. Keep each data file under 300 lines; split a long text across files.
