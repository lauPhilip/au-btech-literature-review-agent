# Web

The website around the review: what search engines and readers get, the security of every request, the limits that keep the server fair, the shared database that lets several instances work as one, and the words of the pages that are written in code. Nothing here runs a step of a review. The tables below group the files by job; each file's header says more.

## Pages written in code

| File | What it is |
|---|---|
| `Glossary.cs` | The plain-language explanations of the terms the app uses, for the help and `/glossary` |
| `Guide.cs` | The method guides under `/guides` (class `Guides`), with `GuideVerifyCitations.cs`, `GuideTenQuestions.cs` and `GuideExample.cs` |
| `TraceableReview.cs` | The page that defines a traceable literature review |
| `Compare.cs` | The comparison pages under `/compare`, with one file per tool compared (`CompareElicit.cs`, `CompareRayyan.cs` and so on) and `CompareOverview.cs` |
| `CitationNumbers.cs` | The site's own citation numbers, computed from the metrics store; its words are in `CitationNumbersText.cs` |
| `PrivacyText.cs` | The longer paragraphs of the privacy page |
| `WikiDocs.cs` | Renders the developer wiki at `/docs` |
| `ToolCitation.cs` | How to cite the tool itself, from the data of `CITATION.cff` |
| `ReadingEase.cs` | The Flesch Reading Ease of a text, the C# twin of the release check's |

## Search engines, health and errors

| File | What it is |
|---|---|
| `SiteSeo.cs` | robots.txt, the sitemap, security.txt, page descriptions and structured data |
| `LlmsTxt.cs` | `/llms.txt` for answer engines and agents |
| `SiteHealth.cs` | `/health`, for uptime monitoring |
| `LoadBalancerHealth.cs` | `/health/live` and `/health/ready` for the load balancer |
| `ErrorPages.cs` | A page for every error status |
| `SiteCulture.cs` | Formats numbers and dates as the paper does, whatever the server's culture |
| `ResponseCompressionSetup.cs` | Compresses JSON, XML and text downloads, never an answer that carries a secret |

## Security and limits

| File | What it is |
|---|---|
| `SecurityHeaders.cs` | The Content-Security-Policy and the other security headers |
| `SecurityUtility.cs` | Cleans pasted API keys and other input before use |
| `PublicNetwork.cs` | The guard that connects only to public addresses, for every address that came from outside |
| `SiteRateLimits.cs` | Rate limits per client address on plain HTTP; `SiteRateLimits.Server.cs` caps request bodies and live connections |
| `ActionLimiter.cs` | Limits the costly actions of the live connection per address and hour |
| `RunQuotaService.cs` | The free runs per address, with `RunQuotaService.Cancel.cs` (a run given back) and `RunQuotaService.Counters.cs` (where counts live) |
| `ArchiveUpload.cs` | Makes the archive upload on `/verify` safe: one check at a time, a temporary file, zip files only |
| `UserApiKeys.cs` | The keys a user entered |

## Downloads, the API page and the widget

| File | What it is |
|---|---|
| `WorkspaceDownloads.cs` | The run downloads under `/api/workspace/{id}/` |
| `DepositDownload.cs` | The archive to share on Zenodo or OSF |
| `MetricsDownloads.cs` | The Metrics page's figures as CSV and JSON files |
| `ApiSwitch.cs` | Whether the API is on, and the link from its description to the docs page |
| `ApiDocExamples.cs` | Every example on the API documentation page, checked against the real API in a test |
| `EmbedOptions.cs` | The sites that may frame the review widget (`Embed:AllowedOrigins`) |
| `EmbedSetup.cs` | Switches the widget on and off; it answers 404 while no site is listed |
| `EmbedStarter.cs` | Starts the widget's review with the visitor's own key, never the server's |
| `UiStateContainer.cs` | The state of the review form and dashboard for one browser session |

## The shared database (issue #851)

Several instances can share one MySQL database, named by `ConnectionStrings:Runs`; with it unset, each instance keeps everything in memory and files. Every store has an in-memory version that shares the store's tests.

| File | What it is |
|---|---|
| `SharedDatabase.cs` | The connection, the tables and the version check |
| `SharedDatabaseProbe.cs` | Readiness follows whether the database can be used |
| `LimitStore.cs`, `MySqlLimitStore.cs` | The limit counters |
| `LimitSecret.cs` | The secret behind every counter's HMAC name (`Limits:HmacSecret`) |
| `SharedLimits.cs` | Puts the quota and the other limits in the shared store, with a memory fallback |
| `KeyRing.cs`, `MySqlKeyRingStore.cs` | The Data Protection key ring |
| `RunIndex.cs`, `MySqlRunIndex.cs` | Which instance holds a live run, so another can ask it to cancel |
| `RunQueue.cs`, `MySqlRunQueue.cs` | The one waiting line and the slots that all instances share |
| `SharedRuns.cs` | The heartbeat, the takeover of runs whose instance went silent, and the switch that turns the shared line on |

The pages that use these files are in `Components/Pages/` (see its README). Limits and abuse are on [wiki page 10](../../docs/wiki/10-limits-and-abuse.md), the reader pages on [wiki page 14](../../docs/wiki/14-reader-pages.md), and the shared database on [wiki page 17](../../docs/wiki/17-operations-and-deployment.md).
