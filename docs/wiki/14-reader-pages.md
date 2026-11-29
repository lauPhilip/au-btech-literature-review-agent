# 14. Pages for readers: guides, the definition and the numbers

The site's first ten indexed pages each describe a feature. A researcher who has never heard of the tool does not search for a feature, though. They search for an answer: how to check AI citations, or what to ask of an AI review tool. Issue #614 asked for a few pages that give those answers honestly, in the tone of the glossary, and that link to where this tool does what they describe. This page explains how those pages are built and the rules they keep.

## The rule: written in code, never by a model

Every word on these pages is written in the repository, as the glossary is. No model writes any of it at run time, and no text from a run reaches it except figures counted in code. The text is held as data in classes under `Web/`, so a test can read every paragraph without starting a browser.

| Address | Class | Issue |
|---|---|---|
| `/guides/verify-ai-citations` | `Web/GuideVerifyCitations.cs`, with `Web/GuideExample.cs` | #631 |
| `/guides/ten-questions` | `Web/GuideTenQuestions.cs` | #632 |
| `/traceable-literature-review` | `Web/TraceableReview.cs` | #630 |
| `/citation-numbers` | `Web/CitationNumbersText.cs` for the words, `Web/CitationNumbers.cs` for the figures | #620 |

`Web/Guide.cs` holds the shape they share (`Guides.Page` and `Guides.Section`) and lists all four pages in `Guides.All`: the definition, the two guides, then the numbers. A paragraph may hold a link written as `[words](/path)`. `Guides.Parts` splits it into text and links, and only an address on this site or an `https` address is read as a link, so `javascript:` or `http:` stays text. The page renders every part as text; nothing in a paragraph is ever read as markup.

## How a guide is drawn

`Components/Pages/GuidePage.razor` answers `/guides/{slug}` and finds the guide with `Guides.Find`; any other slug answers 404, and `Find` never returns a page outside `/guides`. The definition and the numbers have pages of their own, `TraceableReviewPage.razor` and `CitationNumbersPage.razor`. It uses the shared `DocPage` template, so a guide looks like the trust pages and lists its sections in the side list. `DocPage` lists the four pages under their own heading, Guides, below the trust pages (`DocPage.GuidePages`). `Components/Layout/GuideBody.razor` draws the sections, one `h2` each, and lets the page add content at the end of a section by its id. The page is rendered once on the server, with no live connection.

The guide on verifying AI citations is written to be useful with any tool, or with none, as a methods handbook is. It has no claims of being best and no comparison table. Its last section shows the three checks as they went for one review in the gallery. `GuideExample.Pick` takes the most recently changed systematic review whose verdicts were recorded, and `GuideExample.Paragraphs` writes the counts from the figures stored with it. A review whose card is switched off, and a multivocal review, stay out, as on `/gallery`. The review's title is shown as text in its own link and is never part of a paragraph, so a title can never be read as a link. When the gallery has no such review, the section says so plainly (`GuideExample.Empty`).

The ten questions each say why the question matters and then where this tool does it, with a link. No other tool is named, so the page stays true however other tools change.

## The definition

`/traceable-literature-review` names the kind of review the tool makes (issue #630). It gives the problem (citations that are made up, mismatched or stretched), the definition (every cited claim leads to a word-for-word quote, checked in code) and the standard: five checks a review must pass, as this tool runs them. It links to the start page, the gallery and the numbers page as the evidence, and it says plainly that traceable does not mean correct.

## The citation numbers

`/citation-numbers` says how the tool's own citations fare (issue #620). `CitationNumbers.From` adds up the lines of the metrics store (`RunMetricsStore.ReadAll`, systematic runs only) each time the page is asked for, so the page is always as fresh as the store and no file is kept for it. It counts the final verdicts (`RunMetrics.CitationsFinal`), the text as the reader gets it, in total, per quarter of completion (newest first) and by model, with the runs and the studies included. A multivocal line is never counted, even if one reaches it, while that module is in preview. The partly supported row is always shown, even at zero, because it is where text goes beyond its sources. Citations the repair removed are not in the shares, since they are no longer in the text, and the page counts them under the table. A share is a whole percentage, and a count above zero is never shown as 0% (`CitationNumbers.Percent`). A line whose time cannot be read counts in the total but in no quarter. With no runs, the page says so in one plain sentence (`CitationNumbersText.Empty`) instead of showing zeros. `CitationNumbersTests` checks the sums on fixture lines written as the store writes them, and `ReaderPagesTests` checks the page drawn from such a file.

## What a new page of this kind needs

A new page needs the same decisions as any public page (the rule in [page 6](06-web-app-and-operations.md#machine-readable-surfaces-robotstxt-llmstxt-and-the-doi)). The guides are in the sitemap (`SiteSeo.IndexedPages`), need no rule in robots.txt because they are for readers, and are listed in llms.txt under Guides (`LlmsTxt.Build`), in the order of `Guides.All`. They are in the pages the accessibility check opens in CI, light and dark (`A11Y_PAGES` and `A11Y_DARK_PAGES` in `ci.yml`). The fit check photographs every page named in `FIT_PAGES` and prints the pictures in the job log between `FIT-SHOT` markers, so a pull request can show a new page where it is reviewed.

`GuidePagesTests` and `ReaderPagesTests` hold the pages to this. Each guide is routed and in the sitemap and llms.txt. Every link on it answers 200, and the part after `#` exists on the page it points to. Every paragraph scores at least 60 on `ReadingEase`, the same bar as the release notes and the API page. The example section is tested with an empty gallery and with one review, including a title written to look like markup. Keep each data file under 300 lines; split a long page's text across files.
