# 8. Setup and configuration

This page is for anyone who runs TraceableAI themselves, on a laptop, a server or in Docker. It covers the keys the tool needs, a local model instead of Mistral, the Docker image, every setting with its default, and how several users share one deployment. It ends with what the checks can and cannot catch, which every user of a result should read.

## Keys and contact address

You need the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) (`dotnet --version` should start with `10.`) and either a Mistral API key or a local model. Keys go into .NET user secrets, so they never end up in git:

```
cd AuBtechReviewAgent
dotnet user-secrets set "MISTRAL_API_KEY" "your-key-here"
dotnet user-secrets set "OpenSources:ContactEmail" "you@example.org"
```

OpenAlex, Crossref and Unpaywall ask callers to give an e-mail address. Unpaywall does not answer without one, and the app logs a warning at start-up when it is missing. Start the app with `dotnet watch`. NuGet packages are restored on the first build, and the terminal shows the address.

The sources differ in what they need.

| Source | What it needs |
|---|---|
| arXiv, Crossref, Semantic Scholar | No key. A free Semantic Scholar key (`OpenSources:SemanticScholarApiKey`) only raises its rate limit |
| OpenAlex | A free key from openalex.org/settings/api, set as `OpenSources:OpenAlexApiKey` (on the server `OpenSources__OpenAlexApiKey`). Without one the daily budget is tiny and shared by everyone on the same address, so most queries and citation-chaining lookups get 429. The key goes in an `Authorization` header, never in an address, so it stays out of the logs and the archive |
| Scopus/ScienceDirect, IEEE Xplore | Each visitor's own key, typed in the API keys dialog or sent in `X-Elsevier-Key` and `X-Ieee-Key`. The server's `ELSEVIER_API_KEY` and `IEEE_API_KEY`, set the same way as the Mistral key, are used only for test runs with the developer token, never for an ordinary visitor ([decision 0019](../decisions/0019-server-source-keys-for-testing.md)) |

The committed `appsettings.json` holds `YOUR_..._PLACEHOLDER` values for the three keys, which the app never treats as keys. With the Mistral provider, a placeholder, or a value with nothing left after the key cleaning, stops the start with "MISTRAL_API_KEY is missing", so a deployment without secrets fails at once rather than with a 401 mid-run. A placeholder Elsevier or IEEE key means "not configured", and that database is skipped. With `Llm:Provider` set to `OpenAI` or `Gemini` the key named in the next section is needed instead, and with `OpenAICompatible` no provider key is needed.

On the server, the same settings are environment variables in `web.config`, with a double underscore between section and name (`OpenSources__ContactEmail`, `Quota__AdminToken`). Where each secret lives is set out on [page 17](17-operations-and-deployment.md#configuration-and-secrets).

## Running on OpenAI, Gemini or Claude

Mistral is the default, but the same review runs on OpenAI, Google's Gemini or Anthropic's Claude ([decision 0020](../decisions/0020-model-providers.md)). Set the provider and its key; nothing else has to change:

```
dotnet user-secrets set "Llm:Provider" "OpenAI"
dotnet user-secrets set "OPENAI_API_KEY" "your-key-here"
```

For Gemini, use `Gemini` and `GEMINI_API_KEY`; for Claude, `Anthropic` and `ANTHROPIC_API_KEY`. Each provider brings its own address and models (`Llm/ModelProvider.cs`). A `Llm:Model` or `Llm:FastModel` left at Mistral's default names is replaced by the provider's own, which on 9 December 2026 are `gpt-6.2-astra` and `gpt-6-luna` for OpenAI `gemini-pro-latest` and `gemini-flash-latest` for Gemini, and `claude-opus-5-5` and `claude-haiku-5-5` for Claude. Set them to pin other models, and add their prices under `Metrics:Prices` for the cost estimate. A provider name that is not known stops the app at startup.

Every decision is asked for at temperature 0. Some models refuse a temperature or `top_p`; the client then leaves that field out for the rest of the run and asks again, and `llm-calls.json` records no temperature for those calls, so the run's record shows that they ran at the model's own default.

Claude is called on its own Messages API through the official Anthropic SDK (`Llm/AnthropicChatService.cs`), because its OpenAI layer is meant for testing only and refuses JSON mode. Current Claude models take no temperature, so every Claude call runs at the model's default and `llm-calls.json` records none. The protocol, and the methods text for screening, the third reading and extraction, then say those stages ran at the model's default temperature rather than at temperature 0, and so does the methods text for an OpenAI or Gemini model that refused a temperature (#1371). The multivocal protocol, screening method and statement on AI use do the same (#1376). The JSON answer is asked for in the prompt and checked in code like any other. `Llm:ReasoningEffort` and `Llm:StageReasoningEffort` go into Claude's `output_config.effort`, with `none` sent as `low`. On the models that have one, a declined request is passed to Anthropic's recommended fallback model (`fallbacks: "default"`), and the call log names the model that answered. A visitor's own key is only ever sent to the provider it was given for.

A visitor, an API caller or an MCP client can bring a key for another provider than the server's (#1366, `Llm/ModelChoice.cs`). The run then uses that provider's default models from `Llm/ModelProvider.cs`, a fast model only when the server uses one, and no separate second screener, and the protocol and methods text name that model. Mistral and the server's own provider are always offered, and OpenAI, Gemini and Claude are offered too unless `Llm:OfferOtherProviders` is false ([decision 0024](../decisions/0024-offer-untested-providers.md)). TraceableAI's own benchmark reviews ran on Mistral only (`ModelProvider.Tested`), so the key dialog marks the others "Not tested by TraceableAI", the run's settings in `llm-calls.json` record `UntestedProvider`, and the statement on AI use says the model was not tested by the tool's makers. A key for a provider that is switched off is refused with a plain reason before anything starts, and never falls back to the server's key. When the server's keys for other providers (`OPENAI_API_KEY`, `GEMINI_API_KEY`, `ANTHROPIC_API_KEY`) are set besides the default provider's, only developer-token runs may use them, as decision 0019 does for Elsevier and IEEE. A server on an OpenAI-compatible endpoint always uses that endpoint.

## Running with a local model

Any server that speaks the OpenAI chat completions API can replace Mistral, including a local one, so nothing is sent to a commercial provider. With [Ollama](https://ollama.com) running `llama3.1`:

```
dotnet user-secrets set "Llm:Provider" "OpenAICompatible"
dotnet user-secrets set "Llm:Model" "llama3.1"
dotnet user-secrets set "Llm:BaseUrl" "http://localhost:11434/v1"
```

`Llm:ApiKey` is only needed for hosted OpenAI-compatible services. The model name is written into the methods section and `llm-calls.json`. Smaller local models follow the JSON instructions less reliably, so expect more repaired answers and failed screenings than with Mistral Large.

A self-hosted or Docker install can instead let each person pick their own local model in the API keys dialog, and keep Mistral or another provider as the default. Set `Llm:AllowLocalModels` to true (`-e Llm__AllowLocalModels=true` with Docker). The dialog then lists "Local model (Ollama, LM Studio)" and asks for the server's address, the model's name and an optional key (#1403, [decision 0024](../decisions/0024-offer-untested-providers.md)). The calls are made by TraceableAI's server, so the address must be reachable from it: inside Docker, an Ollama on the same computer is `http://host.docker.internal:11434/v1` (add `--add-host=host.docker.internal:host-gateway` on Linux). Only http and https addresses are taken, and the key is not checked before the run. The setting is off by default and stays off on the public site, because there the server would call addresses in its own network on a visitor's word; the dialog shows a link to this page instead. A run on a local model is marked as not tested by TraceableAI, like OpenAI, Gemini and Claude.

## Docker

The live site runs the .NET app on Simply, without Docker. To run TraceableAI elsewhere, use the ready-made image that every release publishes to the GitHub container registry. You do not need to build anything:

```
docker pull ghcr.io/lauphilip/traceableai:latest
docker run -p 8080:8080 -e MISTRAL_API_KEY=your-key -e OpenSources__ContactEmail=you@example.org \
  -v traceable-runs:/app/WorkspaceStore -v traceable-data:/app/App_Data \
  ghcr.io/lauphilip/traceableai:latest
```

Then open http://localhost:8080. The app listens on port 8080 inside the container, and `-p 8080:8080` makes it reachable on the same port of your machine; `-p 9000:8080` would use port 9000 instead. The two volumes keep runs, run quotas, the cache and the metrics store when the container is replaced.

To pin a version, replace `latest` with the version number without the `v`, for example `0.1.0`. A version tag never moves. `latest` follows each new stable release, and a pre-release such as `v0.2.0-rc.1` never becomes `latest`. The image is `ghcr.io/lauphilip/traceableai`. A new package name starts private on GitHub, so the owner must make it public once in the package settings before anyone else can pull it. The older package, `ghcr.io/lauphilip/au-btech-literature-review-agent`, stays available until the owner deletes it, but gets no new versions.

The API key is never part of the image. Pass it when you start the container, or keep it in a file with `--env-file` so it does not stay in your shell history. Anyone who can run `docker inspect` on the container can read its environment, so do not share the host with people you do not trust.

To build the image yourself from a clone, for example to try a change:

```
docker build --build-arg APP_VERSION=$(git describe --tags) -t traceableai .
docker run -p 8080:8080 -e MISTRAL_API_KEY=your-key -e OpenSources__ContactEmail=you@example.org \
  -v traceable-runs:/app/WorkspaceStore -v traceable-data:/app/App_Data traceableai
```

The image is built without the git history, so it cannot read its version from the tag as other builds do ([page 17](17-operations-and-deployment.md#versions)). `APP_VERSION` passes it in. Without it the app calls itself `0.0.0-local`. A build outside Docker needs no argument, as long as the clone has its tags. A clone made with `--depth 1` gets a wrong version, so run `git fetch --tags --unshallow` first.

## Styling

Tailwind CSS is compiled ahead of time into `wwwroot/css/tailwind.css`, which is committed. Node.js is therefore only needed when you change the classes a component uses. Then run `npm ci` once and `npm run build:css` (or `npm run watch:css` while editing) in `AuBtechReviewAgent`, and commit the result. CI fails when the file is out of date.

## Every setting

Every setting can be set in `appsettings.json` (non-secret values only), in user secrets or as an environment variable. The defaults are what a fresh clone runs with: the value in `appsettings.json`, or the code's own where that file is silent. The settings for running several instances, and the per-address limits on requests and actions (`Site:Limits`, `Site:ActionsPerHour`), are on [page 17](17-operations-and-deployment.md#running-more-than-one-instance) and [page 10](10-limits-and-abuse.md).

### The model

| Setting | Default | What it does |
|---|---|---|
| `Llm:Provider` | Mistral | `Mistral`, `OpenAI`, `Gemini`, `Anthropic` or `OpenAICompatible`. The server key is `MISTRAL_API_KEY`, `OPENAI_API_KEY`, `GEMINI_API_KEY` or `ANTHROPIC_API_KEY` |
| `Llm:Model` | mistral-large-latest | The main model. Everything that writes or reasons uses it |
| `Llm:OfferOtherProviders` | true | Lets visitors bring their own key for OpenAI, Gemini or Claude besides Mistral and the server's own provider. False offers only those two |
| `Llm:AllowLocalModels` | false | Lets each visitor name their own OpenAI-compatible model server (address, model, optional key) in the key dialog. For self-hosted and Docker installs only; never on a public site |
| `Llm:BaseUrl` / `Llm:ApiKey` | empty | Address and optional key of an OpenAI-compatible server |
| `Llm:MistralBaseUrl` | https://api.mistral.ai/v1 | Mistral only: where its API is called. The default is Mistral's global endpoint at list price, which names no processing region. `https://api.eu.mistral.ai/v1` (`LlmFactory.MistralEuUrl`) has prompts, papers and answers processed in the EU, at 1.1 times the list price, so it is off by default to keep costs down. Check with `GET /v1/models` on the EU endpoint that both models are served there first. A visitor's own key goes to the same address. Only an https address is used; anything else falls back to the default (`LlmFactory.MistralEndpoint`) |
| `Llm:ReasoningEffort` | low | Mistral, OpenAI, Gemini and Claude: the `reasoning_effort` sent with every call (`low`, `medium` or `high`). Mistral Large 4, which `mistral-large-latest` can point to, always reasons and uses `high` when the setting is left out, which makes a review several times slower. Empty leaves it out. A model that rejects it is asked again without it, and the run stops sending that value |
| `Llm:StageReasoningEffort` | empty | Mistral, OpenAI, Gemini and Claude: a map from stage name to the `reasoning_effort` (`none`, `low`, `medium` or `high`) sent for that stage's calls to `Llm:Model`, such as `"StageReasoningEffort": { "style": "none" }`. A stage not in the map gets `Llm:ReasoningEffort`, so the empty default changes nothing. The stage names are the labels in `llm-calls.json` (`LlmOptions.KnownStages`). Any other effort stops the app at startup, and a stage name no call uses, or a stage that goes to the fast model or the second screener, gives a warning in the log. A rejected effort is dropped for that value only, and `llm-calls.json` records the effort each call was sent, null when none was |
| `Llm:FastModel` | mistral-small-latest (code: empty) | A second model for the short, high-volume checks (`LlmOptions.FastStages`). Empty uses `Llm:Model` for everything. See below |
| `Llm:FastReasoningEffort` | none | The `reasoning_effort` sent to the fast model; `none` switches reasoning off on Mistral Small 4. A model that rejects it is asked again without it |
| `Llm:SecondScreenerModel` | empty | Optional model for the second, independent screening. See below |
| `Llm:SecondScreenerReasoningEffort` | (`Llm:FastReasoningEffort`) | The `reasoning_effort` sent to the second screener when it has a client of its own |
| `Llm:QualityParallelism` | 8 | How many items one run sends to `Llm:Model` at once: extraction, coding, writing and the multivocal quality checklist, and every stage when there is no fast model. A reasoning model takes 30 to 110 seconds a call, so more at once shortens a review. When unset, the earlier name `Llm:ScreeningParallelism` is read, so an older server configuration still works. The multivocal writer uses this width for its writing and its citation checks alike |
| `Llm:FastParallelism` | 16 | How many items one run sends to the fast model at once (`LlmOptions.ParallelismFor`). Those calls are short and bound by waiting, so they run wider. Without a fast model these stages use `Llm:QualityParallelism`. The two screenings of a record run together, so screening can have twice this many calls in flight |
| `Llm:RetryAsEdit` | false | How a rejected answer is sent back. Off, the whole prompt goes again with the problem at the end and the model writes its answer again. On, the model gets its own rejected answer with the problem and fixes only that, which should be quicker and cheaper; the checks are the same. It stays off until benchmark runs show the verdicts do not move. `llm-calls.json` names the form of every send-back in `RetryForm`. See [page 1](01-system-overview.md#the-model-boundary) |

Each step of a review goes to one of up to three models, as the diagram shows. `LlmOptions.ModelFor` picks the model for a stage, and `LlmFactory.CreateForReview` (`Llm/LlmFactory.cs`) builds the clients, for the systematic and the multivocal review alike.

```mermaid
flowchart LR
    S["Stages of a run"] --> F["Fast model<br/>peer-review filter, first screening,<br/>citation check and re-check"]
    S --> M["Main model<br/>quality checklist, map, extraction,<br/>coding, synthesis, writing, repair"]
    S --> X["Second screener<br/>stage screening-second"]
    X -. "not set" .-> F
    F -. "not set" .-> M
```

**The fast model** takes the stages `peer-review-filter`, `screening`, `screening-second`, `citation-check` and `citation-recheck`. The multivocal review uses the same labels (`MultivocalScreener` for its screenings, the shared grounding for its checks), so it routes the same way; its quality checklist and sense check stay on `Llm:Model` too. Screening decisions and citation checks are cached per model. The methods text, the protocol, the statement on the use of AI and `llm-calls.json` name the model of each step. In the multivocal review, `multivocal-screening.json` and `mlr-paper.json` (`CheckModel`) name the model that answered.

**The second screener** makes the two screenings more independent. Two prompts on one model share its blind spots, so their kappa can look better than the real agreement. When set, `screening-second` goes to this model, which gets its own client and limit, unless it is the main model, whose client it reuses. Empty, or the same model as the first screening, changes nothing. With it, `llm-calls.json` records the model of every second screening, screening decisions are cached under it, and the ledger's `RunSettings.SecondScreenerModel` names it (left out when there is none). The protocol, the methods text, the limitations, the statement on AI use and the manifest name both models, and the agreement sentence says the agreement is between two models, not between people. The multivocal review uses it too: `multivocal-screening.json` gets a `SecondModel` field (left out when there is none), and its protocol, method, data appendix and statement on AI use name both models, so Cohen's kappa on the audit sample reads as agreement between two models rather than the stability of one.

### Sources and citation chaining

| Setting | Default | What it does |
|---|---|---|
| `OpenSources:ContactEmail` | empty | Contact address for OpenAlex, Crossref and Unpaywall |
| `OpenSources:SemanticScholarApiKey` | empty | Optional Semantic Scholar key (secret) |
| `OpenSources:OpenAlexApiKey` | empty | OpenAlex key (secret); without it most OpenAlex queries are refused once the small keyless budget is used up |
| `Tavily:ApiKey` | empty | Tavily search key (secret; `Tavily__ApiKey` on the server) for the lean grey literature review being built (decision 0026). Without it a web run stops before its search and says why. Each search string costs one credit |
| `OpenSources:ChainingPerPaper` | 5 | References and citing papers taken per included paper in citation chaining |
| `OpenSources:SeedStudies` | 10 | With citation chaining on, how many included studies, those with the most citations per year, are built out further as seeds (0 switches the seed step off; at most 50) |
| `OpenSources:SeedChainingPerDirection` | 20 | References and citing works kept per seed, those with the most citations per year first (at most 100) |

### Runs and quotas

| Setting | Default | What it does |
|---|---|---|
| `Quota:FreeRunsPerDay` | 3 | Runs per client address per day on the server key |
| `Quota:GlobalFreeRunsPerDay` | 50 | Ceiling on server-key runs per day across everyone |
| `Quota:OwnKeyRunsPerHour` | 10 | Hourly cap for visitors using their own model key (Mistral or another provider the server offers) |
| `Quota:FreeTierMaxResults` | 5 | Highest "max results per source" on the free tier |
| `Quota:AdminToken` | empty | Developer access token (secret); removes the limits and opens the Metrics page |
| `Quota:UnlimitedInDevelopment` | true | No limit, and the Metrics page open, in the Development environment |
| `Quota:StoragePath` | `App_Data/run-quota.json` | Where the quota counters are kept |
| `Runs:MaxConcurrentRuns` | 3 | Runs allowed to call the model at the same time; the rest wait in line |
| `Runs:MaxRunningPerClient` | 2 | Slots one network address may hold at once; its next run lets others pass |
| `Runs:MaxQueuedPerClient` | 3 | Runs one address may have waiting on top of those running; more are refused |
| `Runs:MaxQueuedRuns` | 100 | The longest the line may be; a run beyond it is refused with "The tool is busy" |
| `Runs:TypicalRunMinutes` | 12 | Minutes per slot for the wait shown in line, until three runs have been timed |
| `Runs:RetentionDays` | 7 | How long a run's results and link are kept |
| `Runs:ScreeningReviewTimeoutHours` | 24 | How long a run waits for the human screening review |
| `Runs:DemoRunId` | empty | A finished run shown on the landing page as "See an example report"; kept and read-only |
| `ReviewModules:Preview` | empty | Modules, or single cards of a live module, shown as a preview while they are being built, such as `["multivocal", "rapid"]`; `appsettings.Development.json` sets that value. A card key opens only that card, so `rapid` previews the rapid review without opening the living one. Their pages open, their cards get a "Preview" chip, and the model card and privacy page describe them (`ReviewModulesOptions.Shows`). It is read only in Development and ignored everywhere else. In production a review is opened and described only once its card is switched on (`Available: true` in its module), the one switch that makes it public |

### The site

| Setting | Default | What it does |
|---|---|---|
| `Site:PublicUrl` | `https://au-btech-literature-review-agent.dk` | The public address used in the sitemap, robots.txt, canonical links and link previews, so search engines see one address whatever host name a visitor used. `appsettings.Development.json` sets it to empty, which uses the address of the request (`http://localhost:5038` with `dotnet watch`). Set your own address when you deploy a copy elsewhere |
| `AllowedHosts` | `*` in `appsettings.json` | The host names the site answers to; any other `Host` header gets 400. See below |
| `Mcp:AllowedOrigins` | empty | Origins besides the site's own that may call `/mcp` from a browser, such as `["https://widget.example.org"]`. A request whose `Origin` is neither the site's own (`Site:PublicUrl`, or the request's own address when that is empty) nor listed is answered 403 as a problem. A request with no `Origin`, as a server-side client sends, always goes through |
| `Embed:AllowedOrigins` | empty | The sites that may show the review widget (`/embed/review`) in an iframe, such as `["https://partner.example"]`. Each entry is an exact `https://host[:port]` (`http` only for `localhost`); anything else is ignored and logged at start-up. While the list is empty, `/embed/*` answers 404. The widget needs the visitor's own Mistral key; see [page 9](09-api-and-mcp.md) |
| `ReverseProxy:KnownProxies` | empty | Only needed when a separate proxy sends `X-Forwarded-For` |
| `Report:SupportStatement` | not set | Funding text printed in every systematic report. Leave it unset on a public site, so each paper says "To be completed by the authors." |

`AllowedHosts` needs care on a public server. The default `*` answers every name. That leaves the `/mcp` Origin check without a second line of defence against DNS rebinding, where an attacker's page on a rebound name sends its own name as both `Host` and `Origin`. On the live server, set it in the server's configuration (an environment variable `AllowedHosts` or the host's settings), not in the repository, to `au-btech-literature-review-agent.dk;www.au-btech-literature-review-agent.dk;localhost`. Keep `localhost` while the reverse proxy or a health check calls the app by that name. List every name the site really answers to, or those calls get 400.

### Synthesis, cache, metrics and gallery

| Setting | Default | What it does |
|---|---|---|
| `Synthesis:ThematicSynthesis` | true | Code the studies and write one subsection per theme |
| `Synthesis:DualCoding` | true | A second, independent theme assignment, with Cohen's kappa |
| `Synthesis:RepairCitations` | true | Rewrite partly and not supported citations, then check again; a second pass rewrites what is still partly supported and removes what is still not supported |
| `Synthesis:SecondCitationCheck` | true | An independent second check of partly and not supported citations |
| `Synthesis:MaxThemes` | 8 | Upper limit on themes |
| `Synthesis:CodingBatchSize` | 6 | Studies per coding call |
| `Cache:Enabled` | true | Reuse search responses and screening decisions; every reuse is marked in the ledger |
| `Cache:SearchResponseHours` | 24 | How long a search response is reused |
| `Cache:ScreeningDecisionDays` | 90 | How long a screening decision is reused |
| `Cache:Folder` | `App_Data/cache` | Where the cache is kept |
| `Metrics:Enabled` / `Metrics:Folder` | true / `App_Data/metrics` | The run metrics store behind the Metrics page |
| `Metrics:Prices:Currency`, `Metrics:Prices:Models:<model>:InputPerMillion`, `CachedInputPerMillion`, `OutputPerMillion` | USD; mistral-large-latest 0.70 / 0.07 / 2.10, mistral-small-latest 0.15 / – / 0.60 | Prices per million tokens for the estimated cost of a run on the Metrics page and in the downloads' `estimated_cost`, worked out when shown, at today's prices. `appsettings.json` sets Mistral's list prices for Large 4 and Small 4. A missing cached price counts cached tokens at the input price. The code holds no prices, because they change: empty the section to turn the cost off, and update it when the provider's prices change |
| `Gallery:Enabled` / `Gallery:Folder` / `Gallery:MaxEntries` / `Gallery:HiddenIds` | true / `App_Data/gallery` / 50 / empty | The gallery of example reports: whether owners can add reports, where the copies are kept (outside the run folders, never in the repository), how many it keeps, and the entry ids an administrator has taken down (12 hex digits each, from the address `/gallery/{id}`) |

## Several users at once

Each run gets its own id, its own folder under `WorkspaceStore/` and its own link, so users never see or overwrite each other's runs. At most `Runs:MaxConcurrentRuns` runs call the model at the same time, whatever kind of review they are. Further runs wait in one fair line, and their pages show their place and a rough wait (see the line on the [operations page](17-operations-and-deployment.md#limits-quota-slots-cache)).

The widths above count the items of one run. On top of them, all runs on the server share one limit per model and key on the calls in flight (`ModelCallLimiter`). The limit is the model's width times `Runs:MaxConcurrentRuns`, and never less than two widths. With the defaults that is at most 24 calls to the main model and 48 to the fast model, however the runs overlap. A run that brings its own key has its own limit. A call that waits for a place counts that wait in its duration in `llm-calls.json`.

A rate limit (429) is tried up to six times, and other temporary errors (408, 5xx, network) up to four. On 429 and 503 the run waits as long as the server's `Retry-After` header asks, in seconds or as a date. Without the header the wait doubles (2, 4, 8 seconds and on, plus up to half a second). No single wait is longer than 60 seconds (`LlmRetryPolicy`), and a call waiting to try again holds no place in the shared limit. Every attempt is counted in `llm-calls.json`. A retry sends the same prompt with the same settings, so decisions and cache keys do not change.

A public deployment runs on the server's own Mistral key, so each visitor gets a small daily quota. Visitors with their own key only have a light hourly cap. Client addresses are never stored, only a keyed hash that is enough to count runs.

A run lives in the app's memory while it works, so it cannot survive a restart of the app. At start-up, runs that were cut off are marked "Interrupted". On Simply (IIS), set the application pool's idle time-out to 0, move the scheduled recycle to a quiet hour, and switch on WebSockets.

## What the checks do and do not catch

The safeguards reduce the problem of unreliable citations. They do not remove it.

The range check only guarantees that every `[n]` exists in the reference list. Whether the paper says what the sentence claims is judged by the citation support check, and that is itself a model's judgement on excerpts. For papers without an open-access full text it only sees the abstract, which is why such gaps are shown as "not enough text to check" rather than as errors. The second check and the repair pass lower the number of partly and not supported citations, and both only accept evidence that is word for word in the paper. What remains orange or red stays visible in the report on purpose.

References are built from source metadata, so they are only as good as what the database returned. The two codings, and the two screenings unless a second screener is set, are two prompts to the same model, so their agreement is an upper bound on what two human reviewers would reach. The extraction and the MMAT appraisal are a model's reading of the text. The prompt-injection markers, the phrase scans and the input checks on the configuration panel make attempts to steer the model visible. They do not make them impossible.

The ledger is what makes errors findable. Before using any output, follow a sample of claims from the report back through the citation audit and the ledger to the source PDFs.
