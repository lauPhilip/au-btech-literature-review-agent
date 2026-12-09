# TraceableAI developer wiki

This wiki explains what TraceableAI does and how its code fits together. If you are new, read [Start here](00-start-here.md) first: it is written for everyone, whether you run reviews, read a paper the tool wrote, manage a project that uses it, or change the code. The numbered pages after it are for developers. They read best in order, and each names the files and methods it describes, so you can keep the code open beside it.

These pages live in `docs/wiki/` in the repository. The site serves them at [/docs](https://au-btech-literature-review-agent.dk/docs), which is the address to cite. They are also copied to the repository's Wiki tab (`.github/workflows/wiki.yml`) whenever they change on master, so edit them here, not in the Wiki tab.

The wiki describes the design as it is now. When you change how something works, change the page that describes it in the same pull request. A wiki that has drifted away from the code is worse than none.

| Page | What it covers |
|---|---|
| [0. Start here](00-start-here.md) | What the tool does, what a run produces, what a reader can trust and should still check, and where to go next |
| [1. System overview](01-system-overview.md) | The parts of the app, how a click becomes a run, and where state is kept |
| [2. The review pipeline](02-review-pipeline.md) | Every step of a review, in order, from "Start review" to the finished report |
| [3. Search and screening](03-search-and-screening.md) | How databases are searched, duplicates removed, each record screened twice, and what the agreement figures mean |
| [4. Evidence and report](04-evidence-and-report.md) | Full texts, references, extraction and appraisal, and writing the report |
| [5. Ledger, archive and data model](05-ledger-and-archive.md) | What a systematic run saves, the metrics store, how the archive and `main.tex` are built, and what each public copy may share |
| [6. The web app](06-web-app-and-operations.md) | The pages: planning and following a review, the report and its printout, the gallery, Metrics, and the shared design |
| [7. Extending and testing](07-extending-and-testing.md) | How to add a source, prompt or step safely, and how the tests are organised |
| [8. Setup and configuration](08-setup-and-configuration.md) | Keys, local models, Docker, every setting, and what the checks do and do not catch |
| [9. The API and the MCP server](09-api-and-mcp.md) | How another tool starts a review with its own key and reads the result |
| [10. Limits against overload and abuse](10-limits-and-abuse.md) | How many requests and actions one address may make, and how bots are stopped |
| [11. Compliance](11-compliance.md) | How every report says it was written with AI, and where the privacy statement is |
| [12. Thematic synthesis: codes and themes](12-thematic-synthesis.md) | How findings become codes and themes, how each theme's subsection is written and checked, and the concept map |
| [13. Accessibility](13-accessibility.md) | What the app does for WCAG 2.2 level AA, and how CI checks it |
| [14. Pages for readers](14-reader-pages.md) | The guides, the definition, the comparisons and the gallery, all written in code |
| [15. main.tex, LaTeX and the self-check](15-paper-and-latex.md) | How the LaTeX paper is built and compiled, and how a finished paper checks itself |
| [16. Citation checks](16-citation-checks.md) | How every citation is checked against a verbatim quote, repaired or marked, and how a reviewer edits a sentence after the run |
| [17. Operations and deployment](17-operations-and-deployment.md) | Start-up, health and logs, search engines, speed, quotas and the waiting line, settings and secrets, security, deploying and versions |
| [18. The discussion, the answers and the closing sections](18-discussion-and-answers.md) | How each research question gets a checked answer, and how the discussion, conclusion, limitations and abstract are held to the evidence |
| [19. The run folder of a multivocal review](19-multivocal-run-folder.md) | The files a multivocal review keeps, how tool names are cleaned, how grey sources are cited, and how page snapshots are taken |
| [20. Screening in the multivocal review](20-multivocal-screening.md) | How grey and academic sources are screened once, and a second time where it matters, with a random audit sample |
| [21. The report style](21-report-style.md) | The one look every review's report shares, where it is kept, and what each review decides for itself |

## The project in one paragraph

TraceableAI is a .NET 10 Blazor Server application. A user enters a research question and eligibility criteria; the app writes a review protocol, searches open scholarly databases, screens every record twice with a language model, follows the citations of the included studies, extracts and appraises each study, codes their findings into themes, writes a PRISMA 2020 report with one cited subsection per theme, and checks every cited sentence against a verbatim quote from the paper it cites, repairing the ones that fail. Everything the model decides is written to a per-run ledger, and the whole run can be downloaded as an archive whose files are fingerprinted in a manifest. Almost all of the logic lives in one class, `PrismaReviewEngine`, split into partial files that sit in the folder of the stage they belong to; the rest are small, single-purpose helpers around it.

## Where the code is

The source is grouped by pipeline stage, so the folders read in the same order as a review runs. [ARCHITECTURE.md](https://github.com/lauPhilip/au-btech-literature-review-agent/blob/master/ARCHITECTURE.md) at the repository root explains the layout, and every folder has a short README of its own.

```
AuBtechReviewAgent/                 the web app
  Program.cs                        start-up: configuration, services, endpoints
  Pipeline/                         the engine core: one run from start to finish, models, progress, cache
  Sources/                          one class per bibliographic database, and how they are called
  Search/                           search strings, de-duplication, saturation
  Screening/                        two independent screenings, exclusion reasons, the human review
  Evidence/                         full texts, data extraction, quality appraisal
  Synthesis/                        themes, grounded writing, the artifact
  Verification/                     citation range and support checks, repair, re-checks
  Report/                           methods text, PRISMA flow, references, archive and manifest
  Runs/                             what happens after a run: ownership, notes, metrics, clean-up
  Llm/                              model access, JSON answers, prompt safety, the call ledger
  Web/                              site pages' helpers: SEO, health, security headers, quota, glossary
  Api/                              the REST API for other tools (off in production until Api:Enabled)
  Mcp/                              the MCP server at /mcp, on the same switch
  Modules/                          one folder per kind of review that has its own pages (Multivocal/, Systematic/)
  Components/Pages/*.razor          the routable pages (landing, New review, Review output, Metrics, ...)
  Components/Dashboard/*.razor      parts of New review (composer, criteria, the seven steps, run summary, ...)
  Components/Paper/*.razor          the parts of a paper page that every kind of review shares
  Components/Layout/*.razor         header, footer, SEO tags, help terms
  wwwroot/                          static files (compiled Tailwind CSS, scripts, images)
AuBtechReviewAgent.Tests/           xUnit tests, all offline, in the same folders as the code they test
tools/ScreeningEval/                command-line tool: screening accuracy against a labelled dataset
deploy/app_offline.htm              the page shown while a new version is uploaded
.github/workflows/                  CI, CodeQL, release, wiki sync
docs/wiki/                          this wiki
```
