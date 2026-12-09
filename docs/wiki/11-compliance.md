# 11. Compliance

TraceableAI writes literature reviews with a language model, so what it hands over is AI-generated text. This page explains how the tool says so, both to a person reading a report and to a machine reading a file. It also points to the site's other legal pages. The site is run by the Department of Business Development and Technology (BTECH) at Aarhus University, and it is meant to behave like an official Aarhus University site. So, like any AU site, it has a privacy notice, an accessibility statement and copyright notes. Each has its own page, and the last two sections of this page say where they are.

## Article 50 of the EU AI Act

Article 50 of the EU AI Act sets transparency duties for AI systems that interact with people or generate content. Two parts of it matter here.

| Part | What it asks | How TraceableAI meets it |
|---|---|---|
| Article 50(2) | The provider of a system that generates text must mark its output in a machine-readable format, so that it can be detected as artificially generated. The duty applies to systems already on the market from 2 December 2026 | Machine-readable marks on every report page, in every main.tex, in the PDF and in the run archive |
| Article 50(4) | A visible disclosure for AI-generated text published to inform the public | The paper's front page, the line above its title and its statement on the use of AI |

Both are met in code. The model writes none of the marks, so no run can leave one out or word it differently.

### What a reader sees

A reader is told in three places that a report was written by AI.

The paper's front page names the tool as its author: "TraceableAI – artificial researcher". A footnote says that it is an AI system, and that the person who planned the review is responsible for its use. A second note says that the review has not been peer reviewed. In the code these are `ArticleInfo.Author`, `AuthorNote` and `NotPeerReviewed`, drawn by `Components/Paper/ArticleFront.razor`.

The line above the title in main.tex reads "AI-GENERATED SYSTEMATIC LITERATURE REVIEW". The multivocal review has its own label in the same place.

The declarations at the end carry a statement on the use of artificial intelligence. Code writes it from what the run recorded: which model did which steps, what a person checked, and how the citations held up. It comes from `Report/AiUseStatement.cs` for the systematic review and `MultivocalPaper.AiUse` for the multivocal review.

### What a machine reads

Every output of both kinds of review also carries marks that software can read. All of them are written by `Report/AiMarking.cs`.

| Output | Where the mark is | What it says |
|---|---|---|
| Report pages (`/spec-matrix/{id}`, `/gallery/{id}`, `/mlr-report/{id}`, `/mlr-paper/{id}`) and their printed copies | Meta tags in the page's head, written by `Components/Layout/AiGeneratedMeta.razor` through `SeoHead`'s `AiGeneratedBy` | `ai-generated` is `true`. `generator` names TraceableAI with its version and commit, the department and the models. `keywords` is `AI-generated`. `ai-models` lists the models when any is recorded |
| The same pages | A schema.org `Report` in an `application/ld+json` block | The creator is the TraceableAI software, `digitalSourceType` is `TrainedAlgorithmicMediaDigitalSource` and `keywords` is `AI-generated` |
| main.tex of both kinds of review | A comment at the top of the file | That the document is AI-generated, by which tool and models, and that the prose was checked but not peer reviewed |
| A PDF made from main.tex | The PDF's document info, set by `hyperref` with `\hypersetup` | Title, author (TraceableAI, an AI system), subject and keywords that say "AI-generated", and creator and producer naming TraceableAI |
| The run archive | `manifest.json` | `"AiGenerated": true`, and a `Generator` block with the tool's name, version, department, address, models and the same statement |

A few details explain why the marks are made this way.

The JSON-LD block does not break the site's Content-Security-Policy. That policy allows only scripts from the site itself. But a script block of type `application/ld+json` is data: the browser never runs it. The landing page already uses one for its own schema.org description. The meta tags are there as well, so a reader that ignores JSON-LD still finds the mark.

In main.tex, `hyperref` is loaded with `hidelinks`, so links are not boxed or coloured and the printed page looks unchanged. It is loaded last, as `hyperref` asks. The PDF's document info is where most PDF readers look first. A full XMP packet would need the `hyperxmp` package, which not every TeX installation has, so it is left out for now.

The manifest's keys follow the style of its other keys. The manifest's own fingerprint covers them, so the mark cannot be removed from a downloaded archive without it showing.

The comment and the `hyperref` lines are part of the systematic review's golden file, `AuBtechReviewAgent.Tests/Report/Golden/systematic-main.tex`. `AiMarkingTests` checks that every mark is present on a report page, in main.tex of both kinds of review and in the manifest.

## Personal data

The privacy page is the site's privacy notice. It lives at `/privacy` (`Components/Pages/Privacy.razor`, with its words in `Privacy.razor.cs` and `Web/PrivacyText.cs`).

It names the Department of Business Development and Technology (BTECH), Aarhus University, as the data controller. It names Mistral AI and the hosting provider as processors. While the server offers another model provider to visitors with their own key (#1387), the page lists that provider too, as a recipient for those runs only. It then says what each part of the tool keeps, and for how long.

| What | How it is kept |
|---|---|
| Network addresses | Used in memory only, for the rate limits, the form bot guard and the run queue. Written to disk only as a keyed fingerprint, for the daily run quota |
| A run's question, settings and results | Kept in the run's folder until the folder is deleted after `Runs:RetentionDays` |
| Edit keys | Kept in the visitor's own browser |
| A report in the gallery | Added only after its owner says yes, with the time of that yes recorded. The owner can withdraw it |
| The Metrics page | Holds quality figures, without questions or addresses |

The periods on the page come from the running configuration, so the page cannot drift from the server's settings. The page also lists the visitor's rights under the GDPR and how to complain to Datatilsynet, the Danish data protection authority. [Page 6](06-web-app-and-operations.md) describes the privacy page alongside the site's other pages.

## Accessibility

The accessibility statement is at `/accessibility` (`Components/Pages/Accessibility.razor`). It follows the order of the statements that Danish public bodies write in Digitaliseringsstyrelsen's WAS-Tool:

| Part of the statement | What it says |
|---|---|
| Scope | Which site the statement covers |
| Compliance status | Partially compliant with WCAG 2.1 level AA, the level that EN 301 549 sets |
| Content that is not accessible | Each known gap, with its WCAG success criterion |
| Preparation | How the statement was prepared, and when |
| Feedback | Where to send feedback |
| Enforcement | The enforcement body, Digitaliseringsstyrelsen |

The known gaps are real ones found in the code. One example is the report's diagram, which has no text description. The statement is checked by axe-core in CI, like the other trust pages. If TraceableAI becomes an Aarhus University service, the statement moves to was.digst.dk and the page links to it. What the app does for accessibility, and how it is tested, is on [page 13](13-accessibility.md).
