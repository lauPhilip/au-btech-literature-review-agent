# 8. Setup and configuration

This page has the details the README leaves out: API keys and contact address, running with a local model, Docker, the Tailwind build, every setting with its default, how several users share a deployment, and what the checks can and cannot catch.

## Keys and contact address

You need the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) (`dotnet --version` should start with `10.`) and either a Mistral API key or a local model. Keys go into .NET user secrets, so they never end up in git:

```
cd AuBtechReviewAgent
dotnet user-secrets set "MISTRAL_API_KEY" "your-key-here"
dotnet user-secrets set "OpenSources:ContactEmail" "you@example.org"
```

OpenAlex, Crossref and Unpaywall ask callers to identify themselves with an e-mail address, and Unpaywall does not answer without one. Scopus/ScienceDirect and IEEE Xplore are optional and use the same pattern with `ELSEVIER_API_KEY` and `IEEE_API_KEY`. arXiv, Semantic Scholar and Crossref need no key; a free Semantic Scholar key (`OpenSources:SemanticScholarApiKey`) only raises its rate limit. OpenAlex has expected a key since February 2026: without one its daily budget is tiny and shared by everyone on the same address, so most OpenAlex queries and citation-chaining lookups are refused with 429. Get a free key at openalex.org/settings/api and set it with `dotnet user-secrets set "OpenSources:OpenAlexApiKey" "<key>"` (on the server: `OpenSources__OpenAlexApiKey`). It is sent as an `Authorization` header, never in an address, so it stays out of the logs and the archive. Start the app with `dotnet watch`; NuGet packages are restored on the first build, and the terminal shows the address.

The committed `appsettings.json` holds `YOUR_..._PLACEHOLDER` values for the three keys. The app does not treat them as keys: with the Mistral provider, a placeholder (or a value with nothing left after the key cleaning) stops the start with the same "MISTRAL_API_KEY is missing" message as a missing key, so a deployment without secrets fails at once instead of with a provider 401 in the middle of a run. A placeholder Elsevier or IEEE key means "not configured", and that database is skipped as when the key is missing. With `Llm:Provider` set to `OpenAICompatible` the Mistral key is not needed.

On the server, the same settings are environment variables in `web.config`, with a double underscore between section and name (`OpenSources__ContactEmail`, `Quota__AdminToken`).

## Running with a local model

Any server that speaks the OpenAI chat completions API can replace Mistral, including a local one, so nothing is sent to a commercial provider. With [Ollama](https://ollama.com) running `llama3.1`:

```
dotnet user-secrets set "Llm:Provider" "OpenAICompatible"
dotnet user-secrets set "Llm:Model" "llama3.1"
dotnet user-secrets set "Llm:BaseUrl" "http://localhost:11434/v1"
```

`Llm:ApiKey` is only needed for hosted OpenAI-compatible services. The model name is written into the methods section and `llm-calls.json`. Smaller local models follow the JSON instructions less reliably, so expect more repaired answers and failed screenings than with Mistral Large.

## Docker

The main deployment is the .NET app on Simply, which does not use Docker. For running elsewhere, every release also publishes a ready-made image to the GitHub container registry. You do not need to build anything. Pull the image of the version you want, or `latest` for the newest stable version:

```
docker pull ghcr.io/lauphilip/traceableai:latest
docker run -p 8080:8080 -e MISTRAL_API_KEY=your-key -e OpenSources__ContactEmail=you@example.org \
  -v traceable-runs:/app/WorkspaceStore -v traceable-data:/app/App_Data \
  ghcr.io/lauphilip/traceableai:latest
```

Then open http://localhost:8080 in your browser. The app listens on port 8080 inside the container, and `-p 8080:8080` makes it reachable on the same port of your machine. Use `-p 9000:8080` to reach it on port 9000 instead. To pin a version, replace `latest` with the version number without the `v`, for example `0.1.0`. A version tag stays fixed. `latest` moves with each new stable release, and a pre-release (such as `v0.2.0-rc.1`) never becomes `latest`.

The image is published as `ghcr.io/lauphilip/traceableai`, a short name that no longer follows the repository name. The first release under this name creates the package as private, so the owner must make it public once, under the package settings on GitHub, before anyone else can pull it. The old package, `ghcr.io/lauphilip/au-btech-literature-review-agent`, is not touched and stays available until the owner deletes it, but it receives no new versions.

The API key is never part of the image. Pass it when you start the container, as above, or keep it in a file with `--env-file` so that it does not stay in your shell history. Anyone who can run `docker inspect` on the container can read its environment, so do not share the host with people you do not trust.

To build the image yourself from a clone of the repository, for example to try a change:

```
docker build --build-arg APP_VERSION=$(git describe --tags) -t traceableai .
docker run -p 8080:8080 -e MISTRAL_API_KEY=your-key -e OpenSources__ContactEmail=you@example.org \
  -v traceable-runs:/app/WorkspaceStore -v traceable-data:/app/App_Data traceableai
```

The two volumes keep runs, run quotas, the cache and the metrics store when the container is replaced.

The image is built without the git history, so it cannot read its version from the tag the way other builds do (page 17, Versions). `APP_VERSION` passes it in; without it the app calls itself `0.0.0-local`. A build on your own machine needs no argument, as long as the clone has its tags: a clone made with `--depth 1` gets a wrong version, so run `git fetch --tags --unshallow` first.

## Styling

Tailwind CSS is compiled ahead of time into `wwwroot/css/tailwind.css`, which is committed, so Node.js is only needed when you change the classes a component uses. Then run `npm ci` once and `npm run build:css` (or `npm run watch:css` while editing) in `AuBtechReviewAgent`, and commit the result; CI fails when it is out of date.

## Every setting

All of these can be set in `appsettings.json` (non-secret values only), user secrets or environment variables.

| Setting | Default | What it does |
|---|---|---|
| `Quota:FreeRunsPerDay` | 3 | Runs per client address per day on the server key |
| `Quota:GlobalFreeRunsPerDay` | 50 | Ceiling on server-key runs per day across everyone |
| `Quota:OwnKeyRunsPerHour` | 10 | Hourly cap for visitors using their own Mistral key |
| `Quota:FreeTierMaxResults` | 5 | Highest "max results per source" on the free tier |
| `Quota:AdminToken` | empty | Developer access token (secret); removes limits and opens the Metrics page |
| `Quota:UnlimitedInDevelopment` | true | No limit, and Metrics page open, in the Development environment |
| `ReverseProxy:KnownProxies` | empty | Only needed when a separate proxy sends `X-Forwarded-For` |
| `Report:SupportStatement` | not set | Funding text printed in every systematic report; leave it unset on a public site, so each paper says "To be completed by the authors." |
| `Runs:MaxConcurrentRuns` | 3 | Runs allowed to call the model at the same time; the rest wait in line |
| `Runs:MaxRunningPerClient` | 2 | Slots one network address may hold at once; its next run lets others pass |
| `Runs:MaxQueuedPerClient` | 3 | Runs one address may have waiting on top of those running; more are refused |
| `Runs:MaxQueuedRuns` | 100 | The longest the line may be; a run beyond it is refused with "The tool is busy" |
| `Runs:TypicalRunMinutes` | 12 | Minutes per slot for the wait shown in line, until three runs have been timed |
| `Runs:RetentionDays` | 7 | How long a run's results and link are kept |
| `ReviewModules:Preview` | (empty) | Modules shown as a preview while they are being built, e.g. `["multivocal"]`: their pages open, their cards get a "Preview" chip, and the model card and privacy page describe them (`ReviewModulesOptions.Shows`). Read only in Development; ignored everywhere else. In production a review is opened and described only once its card is switched on (`Available: true` in its module), which is the one switch that makes it public |
| `Runs:DemoRunId` | (empty) | A finished run shown on the landing page as "See an example report"; kept and read-only |
| `Site:PublicUrl` | `https://au-btech-literature-review-agent.dk` | The public address used in the sitemap, robots.txt, canonical links and link previews, so search engines see one address whatever host name a visitor used. `appsettings.Development.json` sets it to empty, which uses the address of the request (`http://localhost:5038` with `dotnet watch`). Set your own address here when you deploy a copy elsewhere |
| `Mcp:AllowedOrigins` | empty (none) | Origins besides the site's own that may call `/mcp` from a browser, e.g. `["https://widget.example.org"]`. A request with an `Origin` that is neither the site's own (`Site:PublicUrl`, or the request's own address when that is empty) nor listed here is answered 403 as a problem. A request with no `Origin`, as a server-side client sends, always goes through |
| `Embed:AllowedOrigins` | empty (none) | The sites that may show the review widget (`/embed/review`) in an iframe, e.g. `["https://partner.example"]`. Each entry is an exact `https://host[:port]` (`http` only for `localhost`); anything else is ignored and logged at startup. While the list is empty, `/embed/*` answers 404. The widget needs the visitor's own Mistral key; see page 9 |
| `AllowedHosts` | `*` in `appsettings.json` | The host names the site answers to; any other `Host` header is refused with 400. The default answers every name, which leaves the `/mcp` Origin check without a second line of defence against DNS rebinding (an attacker's page on a rebound name sends its own name as both `Host` and `Origin`). On the live server set it in the server's configuration (an environment variable `AllowedHosts` or the host's settings), not in the repository, to `au-btech-literature-review-agent.dk;www.au-btech-literature-review-agent.dk;localhost`. Keep `localhost` while the reverse proxy or a health check calls the app by that name; list every name the site really answers to, or those calls get 400 |
| `Runs:ScreeningReviewTimeoutHours` | 24 | How long a run waits for the human screening review |
| `Llm:Provider` | Mistral | `Mistral` or `OpenAICompatible` |
| `Llm:Model` | mistral-large-latest | The model name sent to the provider |
| `Llm:BaseUrl` / `Llm:ApiKey` | empty | Address and optional key of an OpenAI-compatible server |
| `Llm:MistralBaseUrl` | https://api.mistral.ai/v1 | Mistral only: where its API is called. The default is Mistral's global endpoint at list price, which names no processing region. Set it to `https://api.eu.mistral.ai/v1` (`LlmFactory.MistralEuUrl`) to have prompts, papers and answers processed in the EU; Mistral bills those calls at 1.1 times its list price, so it is off by default to keep costs down (Lau, 27 November 2026). Check with `GET /v1/models` on the EU endpoint that both models are served there first. A visitor's own key goes to the same address. Only an https address is used; anything else falls back to the default (`LlmFactory.MistralEndpoint`) |
| `Llm:FastModel` | mistral-small-latest | A second model for the narrow, high-volume checks of a systematic review: the peer-review filter, both screenings, and the citation check and re-check (`LlmOptions.FastStages`). Everything that writes or reasons stays on `Llm:Model`. The methods text, the protocol, the AI-use statement and `llm-calls.json` name the model of each step, and screening decisions are cached per model. Empty (the code default) uses `Llm:Model` for everything. The multivocal review routes the same stages the same way (`LlmFactory.CreateForReview` in `Program.cs`): its two screenings are labelled `screening` and `screening-second` by `MultivocalScreener` and its citation checks `citation-check` and `citation-recheck` by the shared grounding, so they go to the fast model, while the quality checklist, the map, the extraction, the synthesis, the writing, the repair and its sense check stay on `Llm:Model`. Its screening and citation-check caches are keyed on the model that answers them, `multivocal-screening.json` and `mlr-paper.json` (`CheckModel`) name that model, and its statement on the use of AI names both models and what each did |
| `Llm:FastReasoningEffort` | none | The `reasoning_effort` sent to `Llm:FastModel`; `none` switches reasoning off on Mistral Small 4. A model that rejects it is asked again without it |
| `Llm:SecondScreenerModel` | empty | Optional: a model for the second, independent screening (stage `screening-second`, #777 for the systematic review, #792 for the multivocal review). Two prompts on one model share that model's blind spots, so their kappa can look better than the real agreement; a second model makes the two screenings more independent. `LlmOptions.ModelFor` sends that one stage to it, and `LlmFactory.CreateForReview` gives it its own client and gate, unless it is the main model, whose client it reuses. Empty, or the same model as the first screening, changes nothing. With it, `llm-calls.json` records the model of every second screening, the ledger's `RunSettings.SecondScreenerModel` names it (left out when there is none), screening decisions are cached under it, and the protocol, the methods text, the limitations, the AI-use statement and the manifest name both models; the agreement sentence then says it is agreement between two models, not between people. The multivocal review uses it too (#792): its second screenings go to that model, `multivocal-screening.json` gets a `SecondModel` field (left out when there is none), and the protocol, the method, the data appendix and the statement on AI use name both models, so Cohen's kappa on the audit sample reads as agreement between two models rather than the stability of one |
| `Llm:SecondScreenerReasoningEffort` | (`Llm:FastReasoningEffort`) | The `reasoning_effort` sent to `Llm:SecondScreenerModel` when it has a client of its own |
| `Llm:ReasoningEffort` | low | Mistral only: the `reasoning_effort` sent with every call (`low`, `medium` or `high`). Mistral Large 4, which `mistral-large-latest` can point to, always reasons and uses `high` when the setting is left out, which makes a review several times slower. Empty leaves the setting out. A model that rejects it is asked again without it, and the run stops sending it |
| `Llm:RetryAsEdit` | false | How a rejected answer is sent back (#1037). Off, the whole prompt goes again with the problem at the end, and the model writes its answer again. On, the model gets its own rejected answer back with the problem and is asked to fix only that, which should be quicker and cheaper; the checks are the same. It stays off until benchmark runs (#1018) show the verdicts do not move. `llm-calls.json` names the form of every send-back in `RetryForm`. See page 1 |
| `Llm:QualityParallelism` | 8 | How many items one run sends to `Llm:Model` at the same time: extraction, coding, writing and the multivocal quality checklist, and every stage when there is no fast model. With a reasoning model each call takes 30 to 110 seconds, so more at once shortens a review. `appsettings.json` sets it to 8. Not set, the earlier name `Llm:ScreeningParallelism` is read, so an older server configuration keeps working. The multivocal writer uses this width for its writing and its citation checks alike |
| `Llm:FastParallelism` | 16 | How many items one run sends to `Llm:FastModel` at the same time: the peer-review filter, both screenings and the citation checks (`LlmOptions.ParallelismFor`). Those calls are short and bound by waiting, so they run wider. Without a fast model these stages use `Llm:QualityParallelism`. The two screenings of a record run at the same time, so screening can have twice this many calls in flight |
| `OpenSources:ContactEmail` | empty | Contact address for OpenAlex, Crossref and Unpaywall |
| `OpenSources:SemanticScholarApiKey` | empty | Optional Semantic Scholar key (secret) |
| `OpenSources:OpenAlexApiKey` | empty | OpenAlex key (secret); without it most OpenAlex queries are refused once the small keyless budget is used up |
| `OpenSources:ChainingPerPaper` | 5 | References and citing papers taken per included paper in citation chaining |
| `OpenSources:SeedStudies` | 10 | With citation chaining on, how many included studies, those with the most citations per year, are built out further as seeds (0 switches the seed step off; at most 50) |
| `OpenSources:SeedChainingPerDirection` | 20 | References and citing works kept per seed, those with the most citations per year first (at most 100) |
| `Cache:Enabled` | true | Reuse search responses and screening decisions; every reuse is marked in the ledger |
| `Cache:SearchResponseHours` | 24 | How long a search response is reused |
| `Cache:ScreeningDecisionDays` | 90 | How long a screening decision is reused |
| `Synthesis:ThematicSynthesis` | true | Code the studies and write one subsection per theme |
| `Synthesis:DualCoding` | true | Second, independent theme assignment with Cohen's kappa |
| `Synthesis:RepairCitations` | true | Rewrite partly and not supported citations, then check again; a second pass rewrites what is still partly supported and removes what is still not supported |
| `Synthesis:SecondCitationCheck` | true | Independent second check of partly and not supported citations |
| `Synthesis:MaxThemes` | 8 | Upper limit on themes |
| `Synthesis:CodingBatchSize` | 6 | Studies per coding call |
| `Metrics:Enabled` / `Metrics:Folder` | true / `App_Data/metrics` | The run metrics store behind the Metrics page |
| `Metrics:Prices:Currency`, `Metrics:Prices:Models:<model>:InputPerMillion`, `CachedInputPerMillion`, `OutputPerMillion` | USD; mistral-large-latest 0.70 / 0.07 / 2.10, mistral-small-latest 0.15 / – / 0.60 | Prices per million tokens for the estimated cost of a run on the Metrics page and in the downloads' `estimated_cost`, worked out when shown, at today's prices. The repository's appsettings.json sets Mistral's list prices for Large 4 and Small 4 (issue #504); a missing cached price counts cached tokens at the input price. The code itself holds no prices, because they change: empty the section to turn the cost off, and update it when the provider's prices change |
| `Gallery:Enabled` / `Gallery:Folder` / `Gallery:MaxEntries` / `Gallery:HiddenIds` | true / `App_Data/gallery` / 50 / empty | The gallery of example reports: whether owners can add reports, where the copies are kept (outside the run folders, never in the repository), how many it keeps, and the entry ids an administrator has taken down (12 hex digits each, from the address `/gallery/{id}`) |

## Several users at once

Each run gets its own id, folder under `WorkspaceStore/` and link, so users never see or overwrite each other's runs. At most `Runs:MaxConcurrentRuns` runs call the model at the same time, whatever kind of review they are; further runs wait in one fair line and their pages show the place and a rough wait (see the line on the [operations page](17-operations-and-deployment.md#limits-quota-slots-cache)). The widths above count the items of one run. On top of them, all runs on the server share one limit per model and key on the calls in flight (`ModelCallLimiter`): the model's width times `Runs:MaxConcurrentRuns`, and never less than two widths, so with the defaults at most 24 calls to the main model and 48 to the fast model, however the runs overlap. A run that brings its own key has its own limit. A call that waits for a place in the limit counts that wait in its duration in `llm-calls.json`.

A rate limit (429) is tried up to six times and other temporary server errors (408, 5xx, network) up to four. On 429 and 503 the run waits as long as the server's `Retry-After` header asks, in seconds or as a date; without the header the wait doubles (2, 4, 8 s and on, plus up to half a second). No single wait is longer than 60 seconds (`LlmRetryPolicy`), and a call waiting to try again holds no place in the shared limit. Every attempt is counted in `llm-calls.json`. A retry sends the same prompt with the same settings, so decisions and cache keys do not change. A public deployment runs on the server's own Mistral key, so each visitor gets a small daily quota; visitors with their own key only have a light hourly cap. Client addresses are never stored, only a keyed hash that is enough to count runs.

A run lives in the app's memory while it works, so it cannot survive an app restart; at start-up, runs that were cut off are marked "Interrupted". On Simply (IIS), set the application pool's idle time-out to 0, move the scheduled recycle to a quiet hour, and switch on WebSockets.

## What the checks do and do not catch

The safeguards reduce the problem of unreliable citations but do not remove it. The range check only guarantees that every `[n]` exists in the reference list. Whether the paper says what the sentence claims is judged by the citation support check, which is itself a model judgement on excerpts; for papers without an open-access full text it only sees the abstract, which is why such gaps are shown as "not enough text to check" rather than as errors. The second check and the repair pass lower the number of partly and not supported citations, and both only accept evidence that is verbatim in the paper, but what remains orange or red stays visible in the report on purpose. References are built from source metadata, so they are only as good as what the database returned. The two screenings and the two codings are two prompts to the same model, so their agreement is an upper bound on what two human reviewers would reach. The extraction and MMAT appraisal are a model's reading of the text. The prompt-injection markers, the phrase scans and the input checks on the configuration panel make steering attempts visible; they do not make them impossible.

The ledger is what makes errors findable: before using any output, follow a sample of claims from the report back through the citation audit and the ledger to the source PDFs.
