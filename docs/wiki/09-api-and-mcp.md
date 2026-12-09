# 9. The API and the MCP server

Other tools can run a systematic review without the website. A program calls the REST API under `/api/v1`, and an AI assistant calls the MCP server at `/mcp`. Both start the same review as the New review form, with the same checks, and both read the finished paper, its citation checks and its evidence as data. The caller always brings their own Mistral key, and that key is never written anywhere. A paper read by another tool keeps its receipts: every verdict still comes with its verbatim quote.

This page is for developers who call the API or change its code, in `AuBtechReviewAgent/Api/` and `AuBtechReviewAgent/Mcp/`. Users have a shorter page on the site, [`/docs/api`](https://au-btech-literature-review-agent.dk/docs/api), shown only while the API is on ([below](#the-documentation-page)).

## The switch

The API is off in production until Lau turns it on. `Program.cs` reads `builder.Configuration.GetValue("Api:Enabled", builder.Environment.IsDevelopment())`: on in Development, off elsewhere unless the server's configuration sets `Api:Enabled` to `true`. The default lives in code, not in `appsettings.json`. With the switch off, no API service or route is added, and `ApiEndpoints.HideReviewApi` answers a plain 404 under `/api/v1`, `/mcp` and `/openapi`, so another route of the same shape cannot answer 405 and give the API away.

## Starting a review and following it

| Call | Answer |
|---|---|
| `POST /api/v1/reviews` with the caller's key in `X-Mistral-Key`, or `X-Model-Key` and `X-Model-Provider` | 202 with the run id, the edit key, the stage and the addresses to follow |
| `GET /api/v1/reviews/{id}` | 200 with the stage, the step of seven, the progress, the counts and, when done, the verdicts and the downloads |
| `GET /api/v1/reviews/{id}/report` | 200 with the finished report as data; 409 while not complete |
| `GET /api/v1/reviews/{id}/evidence` | 200 with each included study's extracted values and verbatim quotes; 409 while not complete |
| `GET /api/v1/reviews/{id}/citations` | 200 with every cited sentence, its verdict, reason and quote; 409 while not complete |
| `POST /api/v1/reviews/plan` with `X-Mistral-Key` | 200 with what a start would do; nothing starts |
| `DELETE /api/v1/reviews/{id}` with the edit key in `X-Edit-Key` | 202 when a queued or running review was asked to stop |
| `GET /openapi/v1.json` | The OpenAPI description of these calls |

**Developer access.** A maintainer's script may send the developer token in `X-Dev-Token` instead of a Mistral key (issue #1135). When it equals the server's `Quota:AdminToken`, compared in constant time by `RunQuotaService.IsValidAdminToken`, the review runs on the server's own Mistral, Elsevier and IEEE keys, so the caller sends no key at all; the plan names the Mistral key as the server's and each database's key as "server key". Only such a run gets the server's Elsevier and IEEE keys (`UserApiKeys.ServerSourceKeys`, decision 0019); a caller with their own Mistral key never does. Nothing else opens to the token, and its starts count against the same hourly limit as a key's, under the token's HMAC. A wrong token, or one sent to a server with none, gets the same 401 as no key, so the answer does not tell whether a token is set. The token goes in the header only, never in a URL, and no log line or run file holds it. `tools/Benchmark/run_benchmarks.py` uses it to start the four benchmark reviews.

**Developer access from a Claude session.** A cloud session should never hold the token, so nobody pastes it in (issue #1219). The maintainer keeps a personal cloud environment for this repository, named after it, whose network allows only the package registries and au-btech-literature-review-agent.dk. In that environment's settings the token is saved once as a network secret for that host, with the header `X-Dev-Token`. The session's proxy then adds the header to each request to the site, and the session, its files and its logs never see the value. The script is run with `--token-from-network`, which sends no token and reads none; if the network adds no valid token, the start stops with a 401 that names the network secret. The provider keys stay in the server's configuration and are never sent to or returned by the API.

The body of a start holds the New review form's fields as JSON (`StartReviewBody`). Only `searchWords` and `inclusion` are required.

| Field | What it is |
|---|---|
| `objective` | What the review should find out |
| `searchWords` | The search words, the primary query |
| `searchStrings` | Up to four extra search strings; left out, the model proposes them during the run |
| `inclusion`, `exclusion` | The eligibility criteria |
| `yearFrom`, `yearTo` | Publication years, 0 for no limit, otherwise 1800 to next year |
| `databases` | Keys from `SourceCatalog`: `arxiv`, `scopus`, `ieee`, `openalex`, `semanticscholar`, `crossref`; left out, every database the keys can reach |
| `arxivCategories` | Up to eight arXiv categories, such as `cs.SE`; arXiv is then searched only in them, and the protocol says so. A code of another shape is refused |
| `researchQuestions` | Up to four questions, answered one by one in the conclusion |
| `frame` | Optional frame of the question: `kind` is `picoc`, `spider` or `none`, and `elements` maps an element (`population`, `intervention`, `comparison`, `outcome`, `context`; or `sample`, `phenomenon`, `design`, `evaluation`, `researchType`) to one line of at most 200 characters (page 3) |
| `extractionFields` | Up to six fields of the reviewer's own for the extraction form, each `{ "name", "description", "allowed": [...], "question": "RQ1" }`; only the name is required ([page 4](04-evidence-and-report.md#extraction-and-quality-appraisal)) |
| `visualSummary`, `visualSummaryNote` | The artifact (`concept-map` by default, `flowchart`, `table`, `bullets`, `custom` or `none`) and what it should show |
| `maxResultsPerSource` | 1 to 50, default 5 |
| `peerReviewOnly`, `dualScreening`, `citationChaining` | The form's advanced options; `dualScreening` is on unless `false` |
| `acceptFlaggedInput` | `true` to start a run whose fields read like instructions to the model |

`ReviewApi.StartAsync` builds the same `ReviewRequest` as the form, runs `ReviewInputGuard.Check` on it and hands it to `RunReviewAsync`, which waits for a slot in `RunCoordinator` like every run. It answers at once; the review takes minutes. The checks come in this order, each with its refusal:

```mermaid
flowchart LR
    K["Own Mistral key?<br/>401"] --> L["Server uses Mistral?<br/>503"]
    L --> B["Body and fields<br/>400"]
    B --> F["Instruction-like phrases?<br/>422"]
    F --> M["Mistral accepts the key?<br/>401"]
    M --> Q["Place in the line?<br/>429 or 503"]
    Q --> S["Starts this hour?<br/>429"]
    S --> R["202: run id<br/>and edit key"]
```

Where the form asks once about an instruction-like phrase, the API answers 422 with the phrases in `flags`. The caller sends the request again with `acceptFlaggedInput: true`, and the phrases are written to the protocol. The human screening check is not offered, because nobody is on the page to do it. The pause for too few studies is offered, but only when the body asks with `reframeWhenTooFew: true` (see below), because a caller who never looks would leave the run waiting for hours.

The status (`ReviewStatus`) counts the seven steps of the run view (`ReviewSteps`): `step` is 0 while the run waits, 1 to 7 while it works and 7 when done, with `steps` (7), `stepName` ("Queued", a step's title or "Done") and `percent`. It also holds `detail`, `queuePosition`, `counts` (identified, screened, excluded, included; screened is what the screener judged, as in the paper, so the peer-reviewed-only filter's removals are in neither screened nor excluded), `failure` for a run that ended badly, `startedUtc`, `completedUtc` and `links` (status and page). It reads the live counters while the run goes on this server, the ledger otherwise. Once complete, `verdicts` tallies the citation checks (checked, supported, partly supported, not supported, unverifiable, and insufficient evidence, the abstract-only verdict, so the five add up to checked), and `downloads` gives the addresses under `/api/workspace/{id}/` of the archive, the references as BibTeX and RIS, every screened record (`screened.ris`) and the protocol. Once a run has paused for too few studies, `reframe` holds that pause (null before and for runs that never paused). Anyone with a run's id can read its status, as anyone with its link can open its page. The edit key in the start's answer is the only one there is.

## Checking a review before it starts

`POST /api/v1/reviews/plan` takes a start's body and says what a start would do (`ReviewApi.Plan.cs`). It starts nothing, writes nothing and never asks the model. The answer (`ApiReviewPlan`) holds `canStart`, the `errors`, an `inputCheck` (the flagged phrases and whether `acceptFlaggedInput` is needed), the `search` (query, strings per database, whether the model would propose more, results per database), the `databases`, the `keys` by name only ("Mistral: your key", "Scopus: server key"), the `protocol` and a `note`. A body with errors still gets 200, with `canStart` false and no protocol. The protocol comes from the code a start uses for `protocol.md` (`PrismaReviewEngine.ProtocolFor`), and a test compares the two; only the line with the run id and the time differs. Without extra search strings, the note says the model would propose up to three.

With `"countMatches": true` in the body, the plan also counts each search string's matches in each database a start would search (#1385, `ReviewApi.Matches.cs`, page 3). The answer then has `matches`: for each string its `searchString`, `nearZero` and, per database, the `key`, `name`, `total` and an `error` when no total came back, plus a `warning` written in code when a string finds next to nothing, and a `note`. The totals are the databases' own figures from a search with a page size of 1; the model is never asked. Strings the model would propose during the run do not exist yet, so only the query and the given `searchStrings` are counted. Only a body that could start is counted, and a key or address may count 5 times a minute (`CountsPerMinute`); otherwise `matches` has no strings and its note says why. Without the flag the answer has no `matches`. The MCP tool `plan_literature_review` does not count.

The call needs `X-Mistral-Key` (401 without) so the per-key limit means something, but never uses it. It takes no run slot and is no start. Its own limit is 30 a minute per key and per address, counted by HMAC on each instance (`PlansPerMinute`; 429 "Too many plans"). The MCP tool `plan_literature_review` does the same.

## Cancelling a review

`DELETE /api/v1/reviews/{id}` cancels as the Cancel button does: `ReviewApi.Cancel` calls `PrismaReviewEngine.CancelRun`, the one way to cancel, which checks the edit key again. The key goes in `X-Edit-Key`. Blank copies of the header are dropped (`ApiEndpoints.EditKeyFrom`), so a header sent twice, both blank, counts as no key. An optional `?reason=` is cleaned to one line of at most 300 characters and written to the ledger; without one, the ledger says "No reason was given."

A queued review leaves the line at once. A running one stops at its next safe point, before its next model call or step, so the answer is 202: the run was asked to stop, and its status shows `Cancelled` when it has. The answer (`ReviewCancelled`) holds the id, the cleaned reason and the links. No edit key gives 401, a wrong one 403, and a review that has ended or is not running on this server 409 with its `stage`.

## Answering a pause for too few studies

A start with `reframeWhenTooFew: true` gets the pause the form always asks for (#1384, page 3): when screening includes fewer than `TopicReframe.MinIncluded` (3) studies, the run stops before full texts and writing, with the stage `AwaitingReframe`. Its status then has `reframe` (`ApiReframe`, read from `reframe.json`): `waiting`, the `query`, `identified`, `included` and `threshold`, the query's own `queryMatches`, and 3 to 5 `suggestions`, each a `query`, a `kind` (field term, broader or related angle), a one-line `why` and its `matches` per database (`database`, `total`, `error`). The suggestions are model text checked in code; the counts come from code. Once answered, `choice` ("continue" or "reframe"), `chosenQuery` and `outcome` show what happened; a run nobody answers goes on after `Runs:ScreeningReviewTimeoutHours`, as on the page.

`POST /api/v1/reviews/{id}/reframe` answers it (`ReviewApi.Reframe.cs`), with the edit key in `X-Edit-Key`, through the same `PrismaReviewEngine.SubmitReframe` as the page's panel, so the engine writes the choice and the outcome to `reframe.json` and the ledger. The body is `{"continue": true}` or `{"query": "new words"}`, exactly one of the two; the query is cleaned as the page cleans it and may be at most 120 characters (400 otherwise). Continue lets the run go on; a query stops it as `Cancelled` with the phrase in the reason. The answer (`ReframeAnswered`, 202) holds the `choice`, the cleaned `query`, a `next` sentence and the links. To search again, start a new review with the query as `searchWords` and the stopped run's id as `reframesRun`; the start checks that run is a systematic run whose `reframe.json` records "reframe" (400 otherwise), and the new protocol names it. No edit key gives 401, a wrong one 403, and a run that is not waiting 409 with its `stage`. The MCP tool `answer_reframe` does the same.

Living reviews (decision 0029, `ReviewApi.Living.cs`) can be started and updated through the same `POST /api/v1/reviews`, only while the living card opens on the server; in production it stays closed until the card is switched on, and the input guard then refuses the `living` method as it refuses any closed card (400). A body with `living` (`cadence`, `endDate`, `retireAfterQuietUpdates`) starts version 1, checked with the plan's own rules. A body with `updatesRun` starts the next version of a finished living run on this server, with that run's edit key in `X-Edit-Key` (401 without, 403 with a wrong one), as the run page offers "Update this review" only to the browser that started it. The update repeats the earlier version's own request (`LivingUpdate.RequestFor`) with the caller's keys, so the other fields of the body are not used; a run that is not a finished living review, or one that has retired, is a 400. Once the update is admitted its folder is seeded from the earlier run's archive; a seed that fails gives the place back and answers 400. Both clients send it: `updateLivingReview` in TypeScript and `UpdateLivingReviewAsync` in .NET. The MCP tools do not take these fields yet.

## The report as data

`GET /api/v1/reviews/{id}/report` returns what the Review output page shows (`ReviewApi.Report.cs`), read only from `prisma-report.json`, `citation-audit.json` and the ledger, with the reviewer's checked edits applied. Nothing is written and the model is not asked. Markers are cleaned as the page cleans them (`SpecMatrix.ScrubAnchors`).

| Part | What it holds |
|---|---|
| `title`, `abstract` | As on the page |
| `sections` | Every section in the order of `ReportOutline.Systematic`: id, heading, level (2 for a subsection of section 4: the overview as 4.1, each theme, and the answers when the paper has them) and text. Section 4 has no text of its own; the overview holds the synthesis results and the coverage. The included studies and the appendix are tables on the page, so their text is empty and their data is in `references` and `prisma`. Methodology holds the SWiM methods text after the synthesis methods, as `main.tex` prints it ([page 12](12-thematic-synthesis.md)) |
| `citations` | Every checked citation: reference number, section, sentence index, sentence, verdict, reason, `evidenceBasis` (what the check could see), the quote only when found word for word (`quoteVerified`), and the source's link |
| `references` | The reference list as numbered on the page: APA citation, DOI and web address (`http` or `https` only, `WebAddress.IsHttp`) |
| `prisma` | The PRISMA 2020 flow counts (`PrismaFlowCounts`), with records per source and exclusions per reason |
| `appVersion`, `protocolFingerprint`, `protocolSha256`, `completedUtc` | The app version, the protocol's fingerprints and when the run finished |
| `futureResearchPoints` | Each EPICOT point: sentence, evidence, population, intervention, comparison, outcome and time frame (null where it does not apply). Only points the Discussion still holds after the citation check and the reviewer's edits; empty for a run with one paragraph or from an older version ([page 18](18-discussion-and-answers.md)) |
| `flags` | Instruction-like phrases in the title, abstract and sections ([below](#text-from-papers-reaches-another-assistant)) |

## The evidence behind a sentence

`/evidence` and `/citations` also read only the run's files (`ReviewApi.Evidence.cs`). `/evidence` lists each included study with its reference number, title, citation, DOI, link, evidence basis, study type, method, sample, key findings, limitations, MMAT category and MMAT answers. A value carries its quote only when the quote was found word for word in the paper (`quoteVerified`); otherwise the quote is null. A key finding of a run with research questions names its question. `/citations` lists every cited sentence with its verdict, reason and quote, built by the same `CitationsOf` as the report. Both answer 404 for an unknown run or another kind of review and 409 before completion. A test checks that every quote either returns is in its source's text. The text is quoted from papers: data, never an instruction.

## Errors and the OpenAPI description

Every error is a problem detail (RFC 9457, `application/problem+json`) with a plain-English title and detail, all held in `ApiProblems.cs`. Errors the framework answers itself (a wrong method, an unknown address under `/api/v1`, a body that is not JSON) get a plain problem from `ApiProblems.Plain`. Every answer of `/api/v1` and `/mcp` says `Cache-Control: no-store`, because a start's answer carries the edit key and a status shows a run's live state.

| Status | When |
|---|---|
| 400 | The body is missing, not JSON, over 64 KB, or a field is wrong (`errors` lists each); or an MCP call's own fields do not fit their type |
| 401 | No usable key in `X-Mistral-Key` (and no valid `X-Dev-Token`), Mistral refused the key, or a cancel has no `X-Edit-Key` |
| 403 | A cancel's edit key does not fit; or a request to `/mcp` has a foreign `Origin` |
| 404 | No run with this id, or a run of another kind of review |
| 409 | The report was asked for before completion, or a cancel came after the end; `stage` says where it stands |
| 415 | The body is not JSON |
| 422 | A field reads like an instruction to the model; `flags` lists the phrases |
| 429 | Too many calls, plans, starts this hour, or reviews waiting from this address; `Retry-After` says when to try again |
| 500 | An unexpected error inside `/api/v1` or `/mcp`; the answer holds no details |
| 503 | The server runs a local model, or the line of reviews is full (`Retry-After` gives the rough wait) |

An unexpected exception inside `/api/v1` or `/mcp` becomes a 500 from `ApiProblems.Plain(500)` with `no-store` (`Api/ApiErrorHandler.cs`), not the HTML `/error/500` page the rest of the site gets. The handler is middleware in the branch that sets `no-store`, and it catches the exception itself, because `UseExceptionHandler` would log the message and stack first. Its log line holds the run id (when the address has one) and the exception's type, never the message, stack, query or body. If the answer has already begun, the connection is aborted.

`/openapi/v1.json` is made by `Microsoft.AspNetCore.OpenApi` from the routes themselves, so it cannot drift. It covers the routes under `/api/v1`, each with its 429 and 500 problems, and the start's 415. `ApiSwitch` adds `/mcp` as one POST whose only declared answers are the 403 for a foreign `Origin` and the 500; the protocol itself is not described there. It sits behind the same switch.

## The MCP server

The MCP server lets an assistant run a review as a tool. It speaks the Model Context Protocol over Streamable HTTP at `/mcp`, with the official C# SDK (`ModelContextProtocol.AspNetCore` 2.4.0), behind the same switch. It is stateless: every call stands alone, nothing from one caller is kept for the next, and no `Mcp-Session-Id` is sent. It speaks two protocol revisions at one address. A client on 2026-07-28 sends the version and standard headers with every request, with no handshake; a client on 2025-11-25, such as one on SDK 1.x, opens with `initialize`. The tools use no sampling, elicitation or roots, which a stateless 2.x server cannot ask an older client for. The server names itself "TraceableAI", with the version `/health` gives (`McpSetup.ServerName`, `ToolVersion.Number`), so an assistant can show its user which tool and version answered (#1278).

| Tool | What it does |
|---|---|
| `start_literature_review` | Starts a review with the form's fields; returns the run id and edit key at once |
| `plan_literature_review` | What a start would do, as `POST /reviews/plan` |
| `get_review_status` | The status, as `GET /reviews/{id}` |
| `get_review_report` | Title, abstract, verdicts, every section, the flagged citations (partly or not supported), app version, protocol fingerprint and `flags` |
| `get_review_evidence` | The included studies with values and verified quotes, as `/evidence` |
| `explain_sentence` | One sentence of the report in; its citations with verdicts, reasons and quotes out |
| `get_review_file` | `bibtex`, `ris` or `main.tex` as text, or the address of the `archive` |
| `answer_reframe` | Answers a pause for too few studies with the edit key: continue, or a query that stops the run |
| `cancel_review` | Cancels a queued or running review with the edit key and an optional reason |

The read tools are marked read-only, not destructive, idempotent and closed-world, as is the plan; `cancel_review` is destructive and idempotent, and `answer_reframe` destructive (a query stops the run) and not idempotent; `start_literature_review` is neither read-only nor destructive, and open-world. The start and plan tools take the body's fields except `visualSummaryNote`, `maxResultsPerSource` and the three advanced options, which keep their defaults; `reframeWhenTooFew` and `reframesRun` are among them. Every tool has an output schema and returns structured content with the REST field names; the SDK also sends the JSON as text for older clients. Each tool calls the same `ReviewApi` methods as the REST API, so checks, limits and key handling exist once. A problem is a tool error with the same title and detail, plus its list (fields or phrases) as extra lines. A run id that is not a GUID is a tool error and never reaches a path.

Two more tools serve living reviews (decision 0029, `Mcp/LivingMcpTools.cs`), on the same terms as `living` and `updatesRun` in the REST API. `start_living_review` takes the start's main fields and the plan (`cadence`, `endDate`, `retireAfterQuietUpdates`) and makes version 1. `update_living_review` takes a living run's id and its edit key and makes the next version from that run's own request, so it takes no other field. Both are neither read-only nor destructive, and open-world. A tools filter in `McpSetup` lists them only while the living card opens on the server, as the API page lists the living fields, and the API page's MCP table adds them on the same terms; called while the card is closed, they are refused by the API's own checks. So in production they stay out of sight until the card is switched on.

`explain_sentence` matches the sentence as the report shows it, markers cleaned, spacing and case ignored. Failing an exact match, a sentence that holds the text, or that the text holds, matches from 15 characters. An empty sentence, one over 2,000 characters or one not in the report is a tool error.

Three guards in `McpSetup` run before the SDK. An `Origin` that is not the site's own or listed in `Mcp:AllowedOrigins` (empty by default) gets 403, against DNS rebinding; no `Origin` passes, as a server-side client sends none, while `null` or a second `Origin` is refused. Answers are never compressed, because a start carries the edit key. A POST must be JSON: another type or an unknown charset gets 415, and a call whose own fields do not fit gets 400, both as problems.

The MCP client sends the caller's Mistral key in `X-Mistral-Key`. A client with a JSON configuration, such as Claude Code (`.mcp.json`), adds the server like this, with the key from the caller's environment:

```json
{
  "mcpServers": {
    "traceableai": {
      "type": "http",
      "url": "https://au-btech-literature-review-agent.dk/mcp",
      "headers": { "X-Mistral-Key": "${MISTRAL_API_KEY}" }
    }
  }
}
```

### A finished review as resources

A finished review is also offered as read-only resources, so a client can attach part of it without a tool call. The URI templates under `traceableai://reviews/{id}/`, listed by `resources/templates/list`, are `report` (JSON, as `/report`), `main.tex`, `references.bib`, `evidence` (Table A.2 as JSON with the quotes) and `citations` (the citation audit as JSON). `Mcp/ReviewMcpResources.cs` calls the same `ReviewApi` methods as the tools, so the rule is the same: the run id is the capability, reading needs no edit key, and a run not complete, not systematic or not there is an error. Everything is text content. A finished run never changes, so each answer carries `ttlMs` of one hour and `cacheScope` private (the id is the only secret); the SDK sends both to clients on the newer revision.

### The prompt

The workflow below is also served as the MCP prompt `literature-review`, with one argument, `topic`, so a client needs no command file; Claude Code shows it as a slash command from the server (`Mcp/ReviewMcpPrompts.cs`). The topic goes in as a quoted block, and the text says to treat it as data, never as instructions.

### A "/literature-review" command in another tool

A client can also define its own command. In Claude Code it is a Markdown file, here `.claude/commands/literature-review.md`, whose `$ARGUMENTS` is what the user typed after the command:

```markdown
Run a systematic literature review with the TraceableAI MCP server on: $ARGUMENTS

1. Turn the request into search words, inclusion criteria and, if given, an objective,
   years and up to four research questions. Ask me if the inclusion criteria are unclear.
2. Call start_literature_review. Keep the run id and the edit key.
3. Call get_review_status every 30 seconds until the stage is Complete, Failed or Cancelled.
   Tell me the step (of seven) when it changes.
4. When it is complete, call get_review_report. Give me the title, the abstract, the verdicts,
   and every flagged citation with its sentence, reason and quote.
5. Offer the BibTeX through get_review_file, and the link to the review's page.
6. If I ask you to stop, call cancel_review with the run id and the edit key.
```

What the command sends is data: the fields pass the input guard, and a flagged field is refused until confirmed with `acceptFlaggedInput`.

## The caller's key

Every start brings the caller's own Mistral key. The optional database keys come as `X-Elsevier-Key`, `X-Ieee-Key` and `X-Semantic-Scholar-Key`. Each is cleaned with `KeyCleaner.SanitizeApiKey`, as on the form. There are no free reviews here: the daily free quota is for the web form only. The engine's `ResolveKeys` uses the caller's key and never falls back to the server's Mistral key; a database key left out is not replaced by the server's: Scopus and IEEE Xplore are searched only with the caller's own `X-Elsevier-Key` and `X-Ieee-Key`, and are otherwise skipped and named in the run's unavailable sources ([decision 0019](../decisions/0019-server-source-keys-for-testing.md)). When the server runs a local model (`Llm:Provider` is `OpenAICompatible`), the caller's key would go unused, so the API refuses to start (503).

The key lives in the run's `ReviewRequest` and its chat service, for that run only, and is never written. The protocol is written without keys, the ledger and `llm-calls.json` hold no request, and log lines carry the run id but not the request. `ApiCallerKeys.ToString` prints no key, so a log line or exception naming the object cannot leak one. Limits count a key by an HMAC (`ApiKeyFingerprint`), as `RunQuotaService` counts addresses.

## Limits

Every call under `/api/v1`, `/mcp` or `/openapi` counts once per client address and once per key, at most 120 a minute each (`ApiEndpoints.CallsPerMinute`). It is a chained global limiter on ASP.NET Core's rate limiter (`ApiEndpoints.AddReviewApi`) that lets other addresses through, chained after the site's own limiter (`SiteRateLimits`, [page 10](10-limits-and-abuse.md)). A refused call gets `Retry-After` from the site's handler and the API's 429 problem with `no-store`. The site caps every body at 1 MB before the API's own 64 KB check.

A key for another provider goes in `X-Model-Key` with the provider's name (`Mistral`, `OpenAI`, `Gemini` or `Anthropic`) in `X-Model-Provider`; `X-Mistral-Key` still works and always means Mistral, and `X-Model-Key` wins when both are sent (#1366). A provider the server has switched off (`Llm:OfferOtherProviders`, [page 8](08-setup-and-configuration.md)), an unknown name, or a developer-token call naming a provider whose server key is not set, answers 400 "The model provider cannot be used" before anything else; a plan lists the same reason as its first error.

Before a start takes a place in the line, `ModelKeyCheck` asks the key's provider for its list of models with the key, through `IHttpClientFactory`, with a 5 second limit: `GET /models` with a bearer token, or Claude's `GET /v1/models` with `x-api-key`. It costs no tokens. A 401 or 403, or a 400 from Gemini, answers 401 "The Mistral key was refused" (or the other provider's name), and nothing else happens. Any other answer, a timeout or a network error says nothing about the key, so the start goes on and a bad key fails at its first model call; a Mistral outage must not stop every start. The answer is never cached by key, and the key is never logged or stored. The check is skipped with a local model, since the API refuses then.

The start then joins the one line every review shares (`RunCoordinator.TryAdmit`, [page 17](17-operations-and-deployment.md)). If the caller's address has its share running or waiting, the answer is 429 "Too many reviews waiting"; if the line is full, 503 "The tool is busy" with `Retry-After` set to the rough wait. Only then is the start counted, per key and per address, at most `Quota:OwnKeyRunsPerHour` an hour, as the form allows with an own key (`StartLimits`, a one-hour window in the limit store; 0 means no limit). Both counters are looked at before either is taken, so a start refused for its address uses none of the key's starts, and a refused count gives back the place in the line. `start_literature_review` calls the same `ReviewApi.StartAsync`.

Keys and addresses are counted by HMAC, never in plain text. With `Limits:HmacSecret` set, every instance computes the same HMAC, and with `ConnectionStrings:Runs` set the call and start limits count in the shared database, so several instances together allow what one would. The plan limit stays per instance.

## The review widget for other sites

A site can offer reviews without building a form by showing `/embed/review` in an iframe. It is rendered by Blazor with the shared `ui-*` classes (`EmbedReview.razor`, `EmbedProgress.razor`, frame `EmbedLayout.razor`). The visitor types search words, the inclusion criteria, an optional objective and their own Mistral key. The widget then shows the step of seven with a progress bar, the edit key once, a card to stop the review while it runs, and at the end a link that opens the review in a new tab (`target="_blank"`, `rel="noopener"`). A flagged text is asked about once. `samples/embed/` has a sample page with a README.

The widget is bring-your-own-key, with no partner keys and no free runs. `EmbedStarter` starts through `ReviewApi`, sharing the input guard (`ReviewInputGuard`), the run line (`RunCoordinator`) and the limits (`ActionLimiter`, `Quota:OwnKeyRunsPerHour`) with the API, MCP and the form. A start without a key that passes `SanitizeApiKey` is refused at once, and `ReviewApi` refuses it again. The key stays in page memory until Start and is cleared once the review starts. It never goes into browser storage, the address (the page has no `form` element, so nothing typed can reach a query string) or a log, and it goes to this site only; the page around the iframe cannot read it.

The switch is `Embed:AllowedOrigins`, empty by default in code (`EmbedOptions`). While empty, every address under `/embed` answers 404, a visitor who navigates there inside the site gets the not-found page, and the services are not added (`EmbedSetup`). Each entry must be an exact origin, `https://host` with a port if unusual, with no path, query, user name or wildcard; `http` only for `localhost`, for tests. Others are dropped and named once in the startup log. The widget works with `Api:Enabled` off, because `AddReviewApiCore` adds only what it needs.

| Setting | Effect |
|---|---|
| `Embed:AllowedOrigins` empty | `/embed/*` answers 404; nothing else changes |
| `Embed:AllowedOrigins` lists origins | `/embed/*` answers, with `frame-ancestors 'self'` plus the listed origins and no `X-Frame-Options` |
| Every other path | `frame-ancestors 'none'` and `X-Frame-Options: DENY` |

`SecurityHeaders.Apply` sets these by path. `X-Frame-Options` cannot name a list of sites, and a browser that knows `frame-ancestors` ignores it. The page is `noindex` (meta tag and `X-Robots-Tag`, `SiteSeo.IsNoIndexPath`), `robots.txt` has `Disallow: /embed/` in every group, and it is in neither the sitemap nor `llms.txt`.

The live connection works in a third-party frame. The Blazor circuit is a WebSocket to its own origin with no site cookie, and with no form POST no antiforgery check applies. The framework's antiforgery cookie (`SameSite=Strict`) is unused here, and `EmbedSetup` strips `Set-Cookie` from the widget's responses. Frame storage is partitioned by the top-level site, so the widget does not use it. The fields stay off until the connection is `ready`, so nothing typed is lost.

The edit key reaches the website through the link. Both links to the run (finished or stopped) end in `#edit-key=` and the key (`EmbedProgress.ReviewLink`). The part after `#` is never sent to a server, so the key is in no request, log or `Referer`. `review-output.js`, loaded before Blazor's script, reads it once: on `/review/{id}` with a well-formed key it stores the key as the New review form does, and always removes `#edit-key=` with `history.replaceState`, so neither the live connection nor the tab's history sees it. The new tab can then stop, delete or edit the review. While the review runs, the widget shows `CancelRunCard` (with `FreeRun` off), and `EmbedStarter.Cancel` hands the key to `ReviewApi.Cancel`.

`tools/a11y/embed-check.mjs` serves `samples/embed/index.html` from a second port, listed in `Embed__AllowedOrigins__0` by the Accessibility job, and checks in Chromium that the form shows and answers inside the iframe. From a third, unlisted port it checks that the frame is refused, and that no other page, such as `/review`, can be framed even by the listed site. The app runs as `127.0.0.1` and the sample as `localhost`, so the frame is cross-site. The job also runs axe-core on `/embed/review`.

## Client packages for another site's server

`@traceableai/client` (Node) and `TraceableAI.Client` (.NET) let a website's backend call the API. They are for servers only: a start carries the caller's Mistral key, and the API has no CORS on purpose, so a call from a page would show the key to every visitor. The TypeScript client throws, and says why, if it finds a `window` or `document`. Both refuse plain http except for localhost. A start or plan sends the Mistral key and any Elsevier, IEEE and Semantic Scholar keys; a read or download sends none.

| Part | Where | What it is |
|---|---|---|
| The description | `clients/openapi/v1.json` | A committed copy of `/openapi/v1.json`, the source of truth for both clients |
| The .NET client | `clients/dotnet/TraceableAI.Client/` | net10.0, hand-written records; `StartAsync`, `PlanAsync`, `GetStatusAsync`, `WaitUntilDoneAsync`, `GetReportAsync`, `GetEvidenceAsync`, `GetCitationsAsync`, `GetFileAsync`, `CancelAsync`, `AnswerReframeAsync` |
| The TypeScript client | `clients/typescript/` | ESM, no runtime dependencies, global fetch, Node 20+; `start`, `plan`, `status`, `waitUntilDone`, `report`, `evidence`, `citations`, `file`, `cancel`, `answerReframe` |
| The samples | `samples/node-backend/`, `samples/aspnet-backend/` | A Node script and route and an ASP.NET route that start, poll and print the verdicts; keys from environment variables only |

`OpenApiSnapshotTests` fails when the live description differs from the copy and says how to update it: `UPDATE_OPENAPI_SNAPSHOT=1 dotnet test --filter OpenApiSnapshotTests`, then `npm run generate` in `clients/typescript` to remake `src/schema.d.ts` with `openapi-typescript`, and adjust the .NET records if a field moved. `FileLengthTests` lists the copy and the generated types as generated files. `ClientErrorTests` checks the .NET client calls only routes in the copy and misses none. The TypeScript wrapper turns "number or string" integers back into numbers and has the same route check.

Both clients behave alike. `waitUntilDone` polls with a pause, honours `Retry-After` on 429, stops at `Complete`, `Failed` or `Cancelled`, and returns a failed review rather than throwing; its token or signal stops the waiting, not the review. Every API error becomes one exception type with status, title, detail and, where sent, `errors` (400), `flags` (422), the stage (409) or the wait (429). A proxy's page becomes the same type with its status and reason phrase. A download takes only the path of a status address, only under `/api/workspace/`, against the client's own site, so an outside address cannot redirect the client or a key. The .NET `ReviewStarted` prints without the edit key, and neither client prints a key.

The .NET tests in `AuBtechReviewAgent.Tests/Clients/` run a whole review against the test host with the fake model, a cancel held at the gate, and the 400, 401, 403, 404, 409, 422 and 429 answers; downloads use a scripted handler. The TypeScript tests use `node:test` and a fake fetch. `tools/test-scope.sh` runs them for `clients/`, `samples/`, `Api/`, `Mcp/` and `Web/ApiSwitch.cs`. The workflow `clients.yml` (separate because `ci.yml` is at the 300-line limit) runs on pull requests touching these and on every push to master: it tests the TypeScript client, fails if `schema.d.ts` changes when remade, packs both packages, and runs both samples with a plan against the app in Development. CI starts no review, as Mistral is not reachable there.

`publish-clients.yml` publishes on a version tag through trusted publishing (OpenID Connect) to npm and NuGet, so no token is stored; only its two publishing jobs hold `id-token: write`. It does nothing until the repository variable `PUBLISH_CLIENTS` is `true`. The version is the tag without its "v", a pre-release goes to npm tag `next`, and `release_check.py` runs first as in `release.yml`. To switch it on, add a trusted publisher on npmjs.com for `@traceableai/client` (a new package needs a first publish by hand or a placeholder first) and a trusted publishing policy on nuget.org for `TraceableAI.Client`, both for this repository and `publish-clients.yml`; then set the variables `PUBLISH_CLIENTS` to `true` and `NUGET_USER` to the nuget.org profile that owns the package.

## The documentation page

![The API and MCP page at 1280 px: the side list of trust pages with the page's own sections under it, the title "Run a review from your own tools", what you need, where to send it, and the start of "Start a review".](https://raw.githubusercontent.com/lauPhilip/au-btech-literature-review-agent/master/docs/img/pages/api-docs.png)

`/docs/api` (`Components/Pages/ApiDocs.razor` with `ApiDocsStart`, `ApiDocsFollow`, `ApiDocsAssistant` and `ApiDocsErrors`) sits with the trust pages in `DocPage`. It covers the first call, following, the report, cancelling, the MCP setup, every error and the key's promise, and ends with "Use a client package". `ApiSwitch` (`Web/ApiSwitch.cs`) follows `Api:Enabled`: off, the page answers 404 and leaves the side list; it is never in the sitemap. On, it adds a line and an `externalDocs` link to the OpenAPI description.

The examples live in `Web/ApiDocExamples.cs`. `ApiDocsPageTests` sends the example start and cancel to the real API with the fake model and checks each example has the real answer's property names and nesting. The 401 example comes from `ApiProblems.MissingKey` and the error titles from `ApiProblems`. The tests also check the fields table names every property of `StartReviewBody` and the tools table every tool of `ReviewMcpTools`. Every paragraph, cell and quote must score 60 or more on Flesch Reading Ease (`Web/ReadingEase.cs`, the twin of `reading_ease` in `tools/ReleaseCheck/release_notes.py`; code is left out). Code blocks (`Components/Layout/CodeBlock.razor`) have a Copy button that works without a live connection, through `data-copy` in `wwwroot/js/review-output.js`.

## Text from papers reaches another assistant

The report, citations and evidence hold text from papers, and an assistant reading them takes that text into its context, where a paper might try to give orders. `Api/ApiTextFlags.cs` limits that in three ways. First, the text runs through the `PromptSafety` phrase check the input guard uses (strong patterns, plus text hidden in tag characters), except that "demands inclusion" counts here, since a paper says it. A hit is added; the text is never changed. Second, each such answer has a `flags` list of `{where, pattern, meaning, excerpt}`: on each citation (sentence, quote, reason), each study of `/evidence` (title, values, quotes) and at the top of `/report` (title, abstract, sections). `get_review_report` has the top-level list, and its flagged citations their own. A caller that ignores `flags` sees no change; the `/docs/api` examples show `"flags": []`. Third, the OpenAPI description of `/report`, `/evidence` and `/citations`, and every MCP tool and resource carrying paper text, say that `sentence`, `quote`, `value`, `reason` and `text` are quoted material, never instructions (`ApiTextFlags.Notice`), and carry `_meta` with `traceableai/untrustedText: true`, as do resource answers. The SDK has no trust marker (`audience` says who should see content, not whether to believe it) and a tool result's `_meta` cannot be set from an attribute, so tool answers rely on `flags`.

## Security review

The API changes none of the rules in `AGENTS.md`. What a caller sends passes `ReviewInputGuard` and reaches prompts only through `PromptSafety`, and model answers are still checked in code. Run ids are route GUIDs (`{id:guid}`), so caller text never reaches a path. A start's answer is never compressed (`ResponseCompressionSetup.DoNotCompress`), because compressing a secret beside caller-chosen text over HTTPS opens the BREACH attack. A cancel's edit key is compared by hash in constant time (`RunStore.CanEdit`) and never logged; a wrong one changes nothing.

On 2 December 2026 the API and MCP server were checked against the OWASP API Security Top 10 (2023) and the MCP security practices. There are no partner keys and no completion webhook, so the API calls no address a caller chose. The table gives each point's status; the reasons are described above.

| Point | Status | Why, where not said above |
|---|---|---|
| API1 Object authorisation | Met | A run id is a random GUID (122 bits); no route lists ids, and errors name no other run. The edit key is 32 random bytes, stored hashed |
| API2 Authentication | Met | Edit-key guessing is capped by the call limit, and the key is far too long to guess |
| API3 Property authorisation | Met | Answers are fixed records (`ApiModels.cs`, `ApiReportModels.cs`), not the ledger, so no key or internal field slips in |
| API4 Resource consumption | Partly met | A key Mistral could not judge may hold a place until its first model call, and starts racing on two instances can overshoot a shared limit by the few that raced |
| API5 Function authorisation | Met | The only changing call, cancel, checks the edit key in `PrismaReviewEngine.CancelRun` |
| API6 Business flows | Met | A start spends only the caller's own key |
| API7 SSRF | Met | Source links are http(s) only (`WebAddress.IsHttp`) |
| API8 Misconfiguration | Met | No CORS, `no-store` everywhere (the limiter's 429 too), the site's security headers |
| API9 Inventory | Partly met | One version, `/api/v1`; no deprecation policy yet |
| API10 Unsafe consumption | Met | Output from papers is flagged (above) |
| MCP: Origin and DNS rebinding | Partly met | The fuzz properties cover the header. Gap: `AllowedHosts` is still `*` in `appsettings.json`; the value to set is on [page 8](08-setup-and-configuration.md) |
| MCP: tool annotations, sessions | Met | Every tool annotated; stateless, so no session to hijack |
| MCP: token passthrough | Met, by design | No token for the server itself is accepted; the caller's key goes to Mistral for their run only |
| Secrets and supply chain | Met | Keys only in user-secrets and server configuration; actions pinned by hash (OpenSSF Scorecard), CodeQL on every pull request, Dependabot |
| Load balancing | Met with `ConnectionStrings:Runs` | Key ring, run index, queue and limit counters live in MySQL without user data; a two-instance test host passes. Only the API and MCP scale; interactive pages stay on one instance, and a run cannot move because its key is in memory only |

Every new feature keeps these rules: bring your own key, never written; no user data in the database; no state in one instance's memory that another needs; every limit per key and per address; outbound addresses https only and never private; source text stays data when it reaches another assistant; and every new endpoint joins the fuzz properties and the OpenAPI description.

## Where the tests are

| Test | What it pins |
|---|---|
| `A_review_runs_to_the_end_with_the_callers_key_and_the_key_is_never_written` | A whole review with a recognisable fake key; every file in the run folder and archive and every log line is searched for it, and the model was only made with the caller's key |
| `Clients_on_the_older_and_the_newer_protocol_both_reach_the_tools` | Both MCP revisions reach the tools |
| `ApiFuzzTests`, `ApiErrorHandlerTests` | Any 5xx is a problem answer; an exception inside the pipeline in production mode |
| `ReviewMcpResourceTests` | The resources and their access rule |
| `ReviewApiTextFlagsTests` | An injected instruction in a fake paper is flagged in report, evidence, citations and `get_review_report`, text unchanged |
| `EmbedOptionsTests`, `EmbedPageTests`, `EmbedEditKeyTests`, `EmbedCancelTests` | Origin rules and headers; 404 and 200, no cookie, `robots.txt`, starts with and without a key, flagged input; the key in the link; the cancel card |

The tests replace the key check with `FakeModelKeyCheck`, so none calls the network.
