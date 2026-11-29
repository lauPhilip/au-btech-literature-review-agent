# 14. Pages for readers: the guides

The site's first ten indexed pages each describe a feature. A researcher who has never heard of the tool does not search for a feature, though. They search for an answer: how to check AI citations, or what to ask of an AI review tool. Issue #614 asked for a few pages that give those answers honestly, in the tone of the glossary, and that link to where this tool does what they describe. This page explains how those pages are built and the rules they keep.

## The rule: written in code, never by a model

Every word on these pages is written in the repository, as the glossary is. No model writes any of it at run time, and no text from a run reaches it except figures counted in code. The text is held as data in classes under `Web/`, so a test can read every paragraph without starting a browser.

| Address | Class | Issue |
|---|---|---|
| `/guides/verify-ai-citations` | `Web/GuideVerifyCitations.cs`, with `Web/GuideExample.cs` | #631 |
| `/guides/ten-questions` | `Web/GuideTenQuestions.cs` | #632 |

`Web/Guide.cs` holds the shape they share (`Guides.Page` and `Guides.Section`) and lists the guides in `Guides.All`. A paragraph may hold a link written as `[words](/path)`. `Guides.Parts` splits it into text and links, and only an address on this site or an `https` address is read as a link, so `javascript:` or `http:` stays text. The page renders every part as text; nothing in a paragraph is ever read as markup.

## How a guide is drawn

`Components/Pages/GuidePage.razor` answers `/guides/{slug}` and finds the guide with `Guides.Find`; any other slug answers 404. It uses the shared `DocPage` template, so a guide looks like the trust pages and lists its sections in the side list. `DocPage` lists the guides under their own heading, Guides, below the trust pages (`DocPage.GuidePages`). `Components/Layout/GuideBody.razor` draws the sections, one `h2` each, and lets the page add content at the end of a section by its id. The page is rendered once on the server, with no live connection.

The guide on verifying AI citations is written to be useful with any tool, or with none, as a methods handbook is. It has no claims of being best and no comparison table. Its last section shows the three checks as they went for one review in the gallery. `GuideExample.Pick` takes the most recently changed systematic review whose verdicts were recorded, and `GuideExample.Paragraphs` writes the counts from the figures stored with it. A review whose card is switched off, and a multivocal review, stay out, as on `/gallery`. The review's title is shown as text in its own link and is never part of a paragraph, so a title can never be read as a link. When the gallery has no such review, the section says so plainly (`GuideExample.Empty`).

The ten questions each say why the question matters and then where this tool does it, with a link. No other tool is named, so the page stays true however other tools change.

## What a new page of this kind needs

A new page needs the same decisions as any public page (the rule in [page 6](06-web-app-and-operations.md#machine-readable-surfaces-robotstxt-llmstxt-and-the-doi)). The guides are in the sitemap (`SiteSeo.IndexedPages`), need no rule in robots.txt because they are for readers, and are listed in llms.txt under Guides (`LlmsTxt.Build`), in the order of `Guides.All`. They are in the pages the accessibility check opens in CI, light and dark (`A11Y_PAGES` and `A11Y_DARK_PAGES` in `ci.yml`). The fit check photographs every page named in `FIT_PAGES` and prints the pictures in the job log between `FIT-SHOT` markers, so a pull request can show a new page where it is reviewed.

`GuidePagesTests` holds the pages to this. Each guide is routed and in the sitemap and llms.txt. Every link on it answers 200, and the part after `#` exists on the page it points to. Every paragraph scores at least 60 on `ReadingEase`, the same bar as the release notes and the API page. The example section is tested with an empty gallery and with one review, including a title written to look like markup. Keep each data file under 300 lines; split a long page's text across files.
