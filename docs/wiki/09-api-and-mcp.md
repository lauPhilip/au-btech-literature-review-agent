# 9. The API and the MCP server

Other tools can start a systematic review and follow it without the website. This page covers the REST API under `/api/v1`, how it keeps the caller's key out of every file, and the limits that apply to it. The code is in `AuBtechReviewAgent/Api/`.

This page is for people who work on the code. For people who use the API, the site has its own page at [`/docs/api`](https://au-btech-literature-review-agent.dk/docs/api), shown only while the API is on: the first call, following, the report, cancelling, the MCP setup, every error with what to do, and the key's promise. See "The documentation page" below.

## The switch

The API is off in production until Lau turns it on. `Program.cs` reads the switch as `builder.Configuration.GetValue("Api:Enabled", builder.Environment.IsDevelopment())`, so it is on in Development and off everywhere else unless `Api:Enabled` is `true` in the server's configuration. The default lives in code, not in `appsettings.json`. With the switch off, `Program.cs` neither registers the API's services nor maps its routes. `ApiEndpoints.HideReviewApi` then answers 404 for every address under `/api/v1` and `/mcp`, because another route that matches the shape of the path would otherwise answer a POST with 405.

## Starting a review and following it

| Call | Answer |
|---|---|
| `POST /api/v1/reviews` with the caller's key in `X-Mistral-Key` | 202 with the run id, the edit key, the stage and the addresses to follow |
| `GET /api/v1/reviews/{id}` | 200 with the stage, the step of seven, the progress, the counts and, when done, the verdicts and the downloads |
| `GET /api/v1/reviews/{id}/report` | 200 with the finished report as data; 409 while the review is not complete |
| `GET /api/v1/reviews/{id}/evidence` | 200 with each included study's extracted values and the verbatim quotes behind them; 409 while the review is not complete |
| `GET /api/v1/reviews/{id}/citations` | 200 with every cited sentence, its verdict, reason and quote; 409 while the review is not complete |
| `POST /api/v1/reviews/plan` with the caller's key in `X-Mistral-Key` | 200 with what a start would do: the protocol, the strings, the databases and keys by name, the input check; nothing starts |
| `DELETE /api/v1/reviews/{id}` with the edit key in `X-Edit-Key` | 202 when a queued or running review was asked to stop; see below |
| `GET /openapi/v1.json` | The OpenAPI description of these calls |

The body of a start holds the New review form's fields as JSON. Only `searchWords` and `inclusion` are required, as on the form.

| Field | What it is |
|---|---|
| `objective` | What the review should find out |
| `searchWords` | The search words, the primary query |
| `searchStrings` | Up to four extra search strings; left out, the model proposes them during the run |
| `inclusion`, `exclusion` | The eligibility criteria |
| `yearFrom`, `yearTo` | Publication years, 0 for no limit |
| `databases` | Keys from `SourceCatalog`: `arxiv`, `scopus`, `ieee`, `openalex`, `semanticscholar`, `crossref`; left out, every database the keys can reach |
| `arxivCategories` | Up to eight arXiv subject categories, such as `cs.SE`; arXiv is then searched only in them, and the protocol says so. A code of another shape is refused |
| `researchQuestions` | Up to four questions, answered one by one in the conclusion |
| `visualSummary`, `visualSummaryNote` | The artifact (`concept-map`, `flowchart`, `table`, `bullets`, `custom` or `none`) and what it should show |
| `maxResultsPerSource` | 1 to 50, default 5 |
| `peerReviewOnly`, `dualScreening`, `citationChaining` | The form's advanced options |
| `acceptFlaggedInput` | `true` to start a run whose fields read like instructions to the model (see below) |

A start goes through the same checks as the form. `ReviewApi.Start` builds the same `ReviewRequest`, runs `ReviewInputGuard.Check` on it, and starts `RunReviewAsync`, which waits for a run slot in `RunCoordinator` like every other run. When a field holds an instruction-like phrase, the form asks once before it starts. The API answers 422 with the phrases instead, and the caller sends the request again with `acceptFlaggedInput: true`; the phrases are then written to the protocol, as with the form. The human screening check is not offered, because nobody is on the page to do it.

The status counts the seven steps the run view shows (`ReviewSteps`): `step` is 0 while the run waits for a slot, 1 to 7 while it works, and 7 when it is done, with `stepName` and `percent` beside it. It reads the live counters while the run is going here and the ledger otherwise. Once the run is complete, `verdicts` holds the tally of the citation checks and `downloads` the archive, the references as BibTeX and RIS, every screened record and the protocol. Anyone with a run's id can read its status, as anyone with its link can open its page. The edit key in the answer to a start is the only one there is, as on the form.

## Checking a review before it starts

`POST /api/v1/reviews/plan` takes the same body as a start and answers with what a start would do, without starting anything, writing a file or asking the model (`ReviewApi.Plan.cs`, issue #842). The answer says whether the review can start (`canStart`), lists the errors, names the flagged phrases and whether the start would need `acceptFlaggedInput`, and gives the search strings, the databases and the key each would use ("Scopus: server key", "Semantic Scholar: your key"; keys are named, never shown). A body with errors still gets 200, with `canStart` false and no protocol. The protocol text comes from the same code a start uses to write `protocol.md` (`PrismaReviewEngine.ProtocolFor`), and a test compares the two; only the line with the run id and the time differs. When no extra search strings are given, the answer says the model would propose them during the run. The call needs the `X-Mistral-Key` header (401 without) so the per-key limit means something, but never uses the key. It never takes a run slot or counts as a start, and has its own limit of 30 a minute per key and per address, counted by HMAC. The MCP tool `plan_literature_review` does the same and is read-only, idempotent and closed-world.

## Cancelling a review

`DELETE /api/v1/reviews/{id}` cancels a review the same way the Cancel button on its page does. `ReviewApi.Cancel` calls `PrismaReviewEngine.CancelRun`, the one way to cancel a run, which checks the edit key again. The key goes in the `X-Edit-Key` header; it is the one that came back with the start. A reason is optional, as `?reason=` in the address. It is cleaned to one line of at most 300 characters and written to the ledger, and without one the ledger says "No reason was given."

A review that waits in line leaves it at once. A running review stops at its next safe point, before its next model call or step, so the answer is 202 and not 200: the run has been asked to stop, and its status shows the stage `Cancelled` when it has. Blank copies of the `X-Edit-Key` header are left out (`ApiEndpoints.EditKeyFrom`), so a header sent twice, both times blank, counts as no key. Without an edit key the answer is 401, with the wrong one 403, and for a review that has ended, or is not running on this server, 409 with its stage.

## The report as data

`GET /api/v1/reviews/{id}/report` returns what the Review output page shows, read from the run's files only: `prisma-report.json`, `citation-audit.json` and the ledger. Nothing is written or asked of the model for the API, and text is cleaned of its markers just as the page cleans it (`SpecMatrix.ScrubAnchors`). `ReviewApi.Report.cs` builds it. `futureResearchPoints` gives the future research as data: each EPICOT point's sentence with its evidence, population, intervention, comparison, outcome and time frame (those that apply, the others null), only for the points the Discussion section's text still holds after the citation check and the reviewer's edits; it is empty for a run that wrote one paragraph or was made before issue #850. The Methodology section's text holds the SWiM methods text after the synthesis methods, as main.tex and the page print it (wiki 12).

| Part | What it holds |
|---|---|
| `title`, `abstract` | As on the page |
| `sections` | Every section in the order of `ReportOutline.Systematic`, with its id, heading, level (2 for a theme under section 4) and text; the included studies and the appendix are tables on the page, so their text is empty and their data is in `references` and `prisma` |
| `citations` | Every checked citation: reference number, section, sentence, verdict, reason, what the check could see, and the quote when it was found word for word (`quoteVerified`), with the source's link |
| `references` | The reference list, numbered as on the page, with the DOI and a web address (only `http` or `https`, `IsWebAddress`) |
| `prisma` | The counts of the PRISMA 2020 flow diagram (`PrismaFlowCounts`) |
| `appVersion`, `protocolFingerprint`, `protocolSha256` | The app version that made the run and the fingerprints of its protocol |

## The evidence behind a sentence

Two more calls read the evidence from the run's files, and nothing is written or asked of the model (`ReviewApi.Evidence.cs`, issue #841). `/evidence` lists each included study with its design, method, sample, key findings, limitations and MMAT answers. Each value carries its quote only when the quote was found word for word in the paper (`quoteVerified`); otherwise the quote is left out. `/citations` lists every cited sentence with its verdict, reason and quote, built by the same `CitationsOf` as the report's `citations`. Both answer 404 for an unknown run or a run of another kind of review, and 409 before the review is complete. The text in both is quoted from papers: it is data, never an instruction. A test checks that every quote either call returns is found in its source's text.

The OpenAPI description at `/openapi/v1.json` is made by `Microsoft.AspNetCore.OpenApi` from the routes themselves, so it cannot drift from them. It covers the routes under `/api/v1`, each with its 500 problem answer, and lists `/mcp` as one POST whose only declared answers are the 403 for a foreign `Origin` and the 500 (the protocol itself is not described there); it is mapped behind the same switch.

Every error is a problem detail (RFC 9457, `application/problem+json`) with a title and a sentence in plain English. `ApiProblems.cs` holds all of them. That includes the errors the framework answers itself, a wrong method (405), an unknown address under `/api/v1` (404) and a body that is not JSON (415), which get a plain problem answer from `ApiProblems.Plain` (issue #817); every answer of `/api/v1` and `/mcp` says `Cache-Control: no-store`, and the start lists its 415 in `/openapi/v1.json`. An exception nobody expected inside `/api/v1` or `/mcp` is answered the same way, as a 500 problem from `ApiProblems.Plain(500)` with `no-store` (`Api/ApiErrorHandler.cs`, issue #855), not as the HTML page `/error/500` that the rest of the site gets in production. The handler is a middleware of the same branch that sets `no-store`, and it catches the exception itself, because `UseExceptionHandler` would log the exception's message and stack first. Its log line holds the run id (when the address has one) and the exception's type, never the message, the stack, the query or the body. An answer that has already begun cannot be replaced, so then the connection is aborted. The fuzz properties of `ApiFuzzTests` check that any 5xx would be a problem answer, and `ApiErrorHandlerTests` throws from inside the pipeline in production mode.

| Status | When |
|---|---|
| 400 | The body is missing, not JSON, larger than 64 KB, or a field is wrong; `errors` lists each one |
| 401 | There is no usable key in `X-Mistral-Key`, Mistral refuses the key (#856), or a cancel has no `X-Edit-Key` |
| 403 | A cancel's edit key does not fit the review; on `/mcp`, an `Origin` header that is not the site's own or in `Mcp:AllowedOrigins` (#853) |
| 404 | No run with this id, or a run of another kind of review |
| 409 | The report was asked for before the review was complete, or a cancel came after the review had ended |
| 500 | An unexpected error inside `/api/v1` or `/mcp`; the answer holds no details (#855) |
| 422 | A field reads like an instruction to the model; `flags` lists them |
| 429 | Too many calls or too many reviews started; `Retry-After` says when to try again |
| 503 | The server runs a local model, so a review could not use the caller's key |

## The MCP server

The MCP server lets another assistant run a review as a tool. It speaks the Model Context Protocol over Streamable HTTP at `/mcp`, with the official C# SDK (`ModelContextProtocol.AspNetCore`), behind the same switch as the REST API. It is stateless: every call stands on its own, and nothing from one caller is kept for the next. The code is in `AuBtechReviewAgent/Mcp/`.

The SDK is version 2.x, which speaks two revisions of the protocol at the same address. A client on the newer revision (2026-07-28) sends the protocol version and standard headers with every request and has no handshake. A client on the older one (2025-11-25), such as one built on SDK 1.x, opens with the `initialize` handshake. The server stays stateless for both, so it keeps no session and sends no `Mcp-Session-Id`. The test `Clients_on_the_older_and_the_newer_protocol_both_reach_the_tools` pins each revision in turn and calls the tools through it. The tools use no sampling, elicitation or roots, which a stateless 2.x server cannot ask an older client for.

| Tool | What it does |
|---|---|
| `start_literature_review` | Starts a review with the form's fields and returns the run id and edit key at once |
| `get_review_status` | The stage, the step of seven, the counts and, when done, the verdicts and the downloads |
| `get_review_report` | The title, the abstract, the verdicts, every section, and the flagged citations (partly or not supported) |
| `get_review_file` | `bibtex`, `ris` or `main.tex` as text, or the address of the `archive` |
| `get_review_evidence` | The included studies with their extracted values and verified quotes, as `/evidence` |
| `explain_sentence` | One sentence of the report in, its citations with verdicts, reasons and quotes out |
| `plan_literature_review` | What a start would do, with nothing started, as `POST /reviews/plan` |
| `cancel_review` | Cancels a queued or running review with the edit key that the start returned, and an optional reason |

Every tool has an output schema and returns structured content with the REST answer's field names; the SDK also sends the same JSON as text for older clients. The read tools are marked read-only, not destructive, idempotent and closed-world; `cancel_review` is destructive and idempotent; `start_literature_review` is neither read-only nor destructive, and open-world, since it starts work on outside databases. `explain_sentence` matches the sentence as the report shows it, with markers cleaned and spacing and case ignored; when no sentence matches exactly, one that holds the given text, or that the text holds, matches from 15 characters. A sentence not in the report is a tool error. Each tool calls `ReviewApi`, the same methods the REST API calls, so the checks, the limits and the key handling exist once. A problem comes back as a tool error with the same plain-English title and detail. A review takes minutes, so the start tool returns at once and the assistant polls the status tool. MCP answers are never compressed, because a start carries the edit key. A POST to `/mcp` must be JSON: another content type or an unknown charset gets 415, and a call whose own fields do not fit their type gets 400, both as problem answers, where the SDK used to make the server answer 500 (issue #817).

The caller's MCP client sends its own Mistral key in the `X-Mistral-Key` header, as for the API. A client that reads a JSON configuration, such as Claude Code (`.mcp.json`), would add the server like this, with the key taken from the caller's own environment:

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

Besides tools, the server offers a finished review as read-only resources, so a client can attach a part of it to a conversation without a tool call. The addresses are URI templates under `traceableai://reviews/{id}/`, listed by `resources/templates/list`: `report` (JSON, as `/report`), `main.tex`, `references.bib`, `evidence` (Table A.2 as JSON, with the verbatim quotes) and `citations` (the citation audit as JSON). They live in `Mcp/ReviewMcpResources.cs` and call the same `ReviewApi` methods as the tools, so the access rule is the same and not weaker: the run id is the capability, no edit key is needed to read, and a run that is not complete, not systematic or not there is an error. Everything is returned as text content, never as instructions; the quotes from papers are data. A finished run never changes, so each answer carries `ttlMs` of one hour and `cacheScope` private (the id is the only secret). The SDK (2.4.0) sets both on `ReadResourceResult`, and sends them to clients on the newer protocol revision. A run that is still going has no resource yet, so no short ttl is needed. The tests are in `ReviewMcpResourceTests`.

### The prompt

The server also serves the workflow below as the MCP prompt `literature-review`, with one argument, `topic`, so a client needs no local command file (in Claude Code it appears as a slash command from the server). The prompt is in `Mcp/ReviewMcpPrompts.cs`. The topic is put into the text as a quoted block and the text says to treat it as data, never as instructions.

### A "/literature-review" command in another tool

A client that does not use the server's prompt can offer a "/literature-review" command on top of this server. In Claude Code a command is a Markdown file, here `.claude/commands/literature-review.md`, whose text becomes the prompt and whose `$ARGUMENTS` is what the user typed after the command:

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

The tools treat what the command sends as data, as the form does: the fields pass the input guard, and a field that reads like an instruction to the model is refused until the caller confirms it with `acceptFlaggedInput`.

## The caller's key

Every start brings the caller's own Mistral key. The other keys are optional headers, as in the form's own keys: `X-Elsevier-Key`, `X-Ieee-Key` and `X-Semantic-Scholar-Key`. Each key is cleaned with `SecurityUtility.SanitizeApiKey`, as the form cleans it.

There are no free reviews through the API. The daily free quota is for the web form only, and without a key nothing starts. With a key, the engine's `ResolveKeys` uses it and never falls back to the server's Mistral key. A database key the caller leaves out falls back to the server's, as on the form. When the server runs a local model (`Llm:Provider` is `OpenAICompatible`), the caller's key would not be used at all, so the API refuses to start a review.

The key lives in the run's `ReviewRequest` and in the chat service made from it, for that run only. It is never written anywhere. The protocol is written from the request without its keys, the ledger and `llm-calls.json` hold no request, and log lines carry the run id but not the request. `ApiCallerKeys.ToString` prints no key, so a log line or an exception that names the object cannot leak one. The rate limiter counts calls per key by an HMAC with a secret that exists only in memory (`ApiKeyFingerprint`), the way `RunQuotaService` counts addresses. The test `A_review_runs_to_the_end_with_the_callers_key_and_the_key_is_never_written` runs a whole review through the API with a recognisable fake key. It then searches every file in the run folder, every file in its archive and every captured log line for it, and checks that the model was only ever made with the caller's key.

## Limits

Two limits guard the API and the MCP server. Each call counts once per client address and once per key, at most 120 a minute each, on every address under `/api/v1` and `/mcp` (`ApiEndpoints.AddReviewApi`, a chained global limiter that lets every other address through). It is chained after the site's own limiter (`SiteRateLimits`, [page 10](10-limits-and-abuse.md)), which lets these addresses through to it; a refused call still gets `Retry-After` from the site's handler and the API's problem answer, and every request body is capped at 1 MB before the API's own 64 KB check. Starting a review counts again, per key and per address, at most `Quota:OwnKeyRunsPerHour` an hour, the same number the form allows with an own key (`StartLimits`, a one-hour window in the limit store). The call limit uses ASP.NET Core's rate limiter. A start looks at the key's and the address's counters before it takes either, so a start refused for its address does not use up one of the key's starts (#856). A key is counted by its HMAC and never held in plain text; since #851 the client address is counted by an HMAC too, so neither is held in plain text. With `Limits:HmacSecret` set, every instance computes the same HMAC, and with `ConnectionStrings:Runs` set both limits count in the shared database, so several instances together allow what one would (wiki page 06). The plan limit stays per instance. Before that, once the body has passed its checks, the start asks Mistral whether the key works (`MistralKeyCheck`, #856): `GET /models` on the server's Mistral address, with the key, through `IHttpClientFactory`, with a 5 second limit. It costs no tokens. A 401 or 403 answers 401 "The Mistral key was refused" and nothing else happens: no place in the line, no start counted. Any other answer, a timeout or a network error says nothing about the key, so the start goes on as before and a bad key fails at its first model call; a Mistral outage must not stop every start. The answer is never cached by key, and the key is never logged or stored. The check is skipped when the server runs a local model, because the API refuses to start then (503). The MCP tool `start_literature_review` calls the same `ReviewApi.StartAsync`, so it behaves the same. The tests replace the check with `FakeMistralKeyCheck`, so none of them calls the network. A start then joins the one line every review shares (`RunCoordinator.TryAdmit`, see the operations page): when the caller's address already has its share of reviews running or waiting, the answer is 429 "Too many reviews waiting"; when the whole line is full, it is 503 "The tool is busy" with `Retry-After` set to the rough wait. Nothing is counted and nothing starts in either case.

## The review widget for other sites

A site that wants to offer reviews without building a form can show the widget in an iframe: the page `/embed/review`, rendered by Blazor like the rest of the site with the shared `ui-*` classes (`EmbedReview.razor`, `EmbedProgress.razor` and the frame `EmbedLayout.razor`). The visitor types search words, which studies to include, an optional objective and their own Mistral key. The widget then shows the step of seven (`ReviewSteps`) with a progress bar, the edit key once, a card to stop the review while it runs, and, when the review is done, a link to it that opens in a new tab and carries the edit key (`target="_blank"`, `rel="noopener"`). A flagged text is asked about once, as on the form. A sample page for site owners is in `samples/embed/`, with a short README.

The widget is bring-your-own-key, as decided in #837: there are no partner keys and no free runs. `EmbedStarter` starts the review through `ReviewApi`, the start that the REST API, MCP and the New review form share their input guard (`ReviewInputGuard`), run line (`RunCoordinator`) and limits (`ActionLimiter`, `Quota:OwnKeyRunsPerHour`) with. A start without a key that passes `SanitizeApiKey` is refused before anything else happens, and `ReviewApi` refuses it again, so the server's key is never a fallback. The key lives in the page's memory for the time it takes to press Start and is cleared when the review has started; it is not put in browser storage, not written to the address (the page has no `form` element, so nothing a visitor types can travel in a query string before the live connection is up) and not logged. It goes to this site only: the widget talks to its own origin, and the page around the iframe cannot read the iframe.

The switch is `Embed:AllowedOrigins`. Its default is empty and lives in code (`EmbedOptions`), not in `appsettings.json`. While the list is empty every address under `/embed` answers 404 and the widget's services are not added (`EmbedSetup`); a visitor who reaches the page by navigating inside the site gets the not-found page too. Each entry must be an exact origin: `https://host`, with a port if it is not the usual one, and with no path, no query, no user name and no wildcard; `http` is allowed for `localhost` only, for tests. Anything else is left out and named in the log once at startup. The widget works with `Api:Enabled` off, because `AddReviewApiCore` adds the services it needs without the REST API and MCP.

| Setting | Effect |
|---|---|
| `Embed:AllowedOrigins` empty | `/embed/*` answers 404. Nothing else changes. |
| `Embed:AllowedOrigins` lists origins | The widget answers, and `/embed/*` sends `frame-ancestors 'self'` followed by the listed origins and no `X-Frame-Options`. |
| Every other path | `frame-ancestors 'none'` and `X-Frame-Options: DENY`, as before. |

The headers are set in `SecurityHeaders.Apply`, which now takes the path and the options. `X-Frame-Options` is left out on the widget's pages because it cannot name a list of sites; a browser that knows `frame-ancestors` ignores `X-Frame-Options` anyway. The page is `noindex` (meta tag and `X-Robots-Tag`, `SiteSeo.IsNoIndexPath`), `robots.txt` has `Disallow: /embed/` in every group, and it is in neither the sitemap nor `llms.txt`.

Whether the live connection works inside a frame of another site, where browsers block third-party cookies, was checked, and the finding is that it does. The Blazor circuit is a WebSocket to the page's own origin and carries no cookie of the site. The page posts no form, so no antiforgery check applies to it. The framework still adds an antiforgery cookie (`SameSite=Strict`) to every Razor page, and a browser drops that cookie in a frame of another site; nothing reads it, and `EmbedSetup` removes `Set-Cookie` from the widget's responses so that the page sets none, which a test pins. Only the interactive path starts a review: there is no form POST. Browser storage of the frame is partitioned by the top-level site, so the widget does not use it. The fields stay off until the live connection is up (`ready`), so nothing typed before then is lost.

The edit key reaches the website through the link, not through storage (issue #925). The frame's storage belongs to the partner's site, so the new tab that opens the review could not find the key there. Both links to the run, for a finished and for a stopped review, now end in `#edit-key=` and the key (`EmbedProgress.ReviewLink`). A browser never sends the part after `#` to a server, so the key is in no request, no server log and no `Referer`. `review-output.js` loads before Blazor's own script and reads that part once: when the path is `/review/{id}` and the key has the edit key's form, it keeps the key in the browser's storage as the New review form does, and in every case it takes `#edit-key=` out of the address with `history.replaceState`. The live connection therefore never sees the key either, and the tab's history no longer holds it. The tab can then stop, delete or edit the review like the browser that started one on the site. While the review waits or runs, the widget also shows the run page's cancel card (`CancelRunCard`, with `FreeRun` off, since the widget never uses a free review). `EmbedStarter.Cancel` hands the key to `ReviewApi.Cancel`, the API's cancel, which checks it again and writes the optional reason to the ledger. The checks are `EmbedEditKeyTests` and `EmbedCancelTests`.

The checks are `EmbedOptionsTests` (the origin rules and the headers per path), `EmbedPageTests` (the real app: 404 and 200, headers on other paths, no cookie, robots.txt, the start with and without a key, flagged input), axe-core on `/embed/review` in the Accessibility job, and `tools/a11y/embed-check.mjs`. That script serves `samples/embed/index.html` from a second local port, which the job lists in `Embed__AllowedOrigins__0`, and checks in Chromium that the iframe shows the form and that the form answers inside it; it then serves the same page from a third, unlisted port and checks that Chromium refuses the frame (`frame-ancestors`), and that no other page of the app, such as `/review`, can be framed even by the listed site. The app is reached as `127.0.0.1` and the sample as `localhost`, so the frame is of another site, as a partner's would be.

## Client packages for another site's server

Two small packages let another website's backend call this API without writing the HTTP calls itself (issue #836): `@traceableai/client` for Node, and `TraceableAI.Client` for .NET. They are for a site's server and never for a browser or an app on a user's device. Every start carries the caller's own Mistral key in `X-Mistral-Key`, and the API has no CORS on purpose, so a call from a page would put that key in front of every visitor. Each client takes the caller's Mistral key and sends it with a start or a plan, together with the optional Elsevier, IEEE and Semantic Scholar keys; a read or a download sends no key at all. There are no partner keys (#837). The TypeScript client throws when it finds a `window` or a `document`, and says why. Both clients refuse plain http except for localhost, because a key would travel with it.

| Part | Where | What it is |
|---|---|---|
| The description | `clients/openapi/v1.json` | A committed copy of the live `/openapi/v1.json`, the source of truth for both clients |
| The .NET client | `clients/dotnet/TraceableAI.Client/` | A net10.0 library with hand-written typed records and `StartAsync`, `PlanAsync`, `GetStatusAsync`, `WaitUntilDoneAsync`, `GetReportAsync`, `GetEvidenceAsync`, `GetCitationsAsync`, `GetFileAsync` and `CancelAsync` |
| The TypeScript client | `clients/typescript/` | ESM, no runtime dependencies, global fetch, Node 20 or newer; the same calls as `start`, `plan`, `status`, `waitUntilDone`, `report`, `evidence`, `citations`, `file` and `cancel` |
| The samples | `samples/node-backend/`, `samples/aspnet-backend/` | A Node script and route and an ASP.NET route that start a review, poll it and print the verdicts; keys come from environment variables only |

The description is the one thing both clients are written against. `OpenApiSnapshotTests` fetches `/openapi/v1.json` from the test host and fails when it differs from the copy, with a message that says how to change it on purpose: `UPDATE_OPENAPI_SNAPSHOT=1 dotnet test --filter OpenApiSnapshotTests` rewrites the file, the way `UPDATE_GOLDEN=1` does for the golden files. After that, run `npm run generate` in `clients/typescript` to make `src/schema.d.ts` again with `openapi-typescript`, and change the .NET records if a field moved. The copy and the generated types are long and nobody writes them by hand, so `FileLengthTests` lists them with the other generated files. The .NET client is written by hand because the surface is small and a code generator needs tooling that the build does not have; `ClientErrorTests` checks that every route it calls is in the copy and that the API has no route the client lacks, so it cannot drift. The TypeScript wrapper turns the description's "number or string" integers back into numbers and has the same check in its own tests.

Both clients behave alike. `waitUntilDone` reads the status with a pause between two looks, waits for the time `Retry-After` names when a call answers 429, stops at `Complete`, `Failed` or `Cancelled`, and returns a failed review instead of throwing; its token or signal stops the waiting but not the review. Every error of the API becomes one exception type that carries the problem: the status, the title, the detail, and, where the server sent them, the fields of a 400 (`errors`), the phrases of a 422 (`flags`), the stage of a 409 and the wait of a 429. A page from a proxy becomes the same type, with the status and its reason phrase. A download takes only the path of an address from the status, and only under `/api/workspace/`, and asks the site the client was made for, so an address from outside cannot send the client, or a key, somewhere else. The edit key stays with the caller: the .NET `ReviewStarted` prints without it, and nothing in either client prints a key.

The .NET tests in `AuBtechReviewAgent.Tests/Clients/` run the client against the test host with the scripted fake model: a whole review from start to report, evidence, citations and verdicts, a cancel while the run is held at its gate, and the 400, 401, 403, 404, 409, 422 and 429 answers. The download routes belong to the app's own engine, which the test host does not replace, so a download is tested against a scripted handler. The TypeScript tests use `node:test` and a fake fetch. `tools/test-scope.sh` maps `clients/` and `samples/` to these tests, and a change under `Api/` or `Mcp/`, or to `Web/ApiSwitch.cs`, runs them too, because the snapshot test fails when the description changes.

The workflow `clients.yml` runs when a pull request touches the clients, the samples or the API's own files, and on every push to master. It installs and tests the TypeScript client, makes `schema.d.ts` again and fails on any difference, packs both packages, starts the app in Development, and runs both samples against it with a plan, which needs no model. A whole review through a client is covered by the .NET tests; the samples start no review in CI, because Mistral's key check and its model are not reachable there. It is a workflow of its own because `ci.yml` is at the 300-line limit.

Publishing is `publish-clients.yml`, on a version tag, with trusted publishing (OpenID Connect) to npm and NuGet, so no token is stored anywhere. Both publishing jobs hold `id-token: write` and nothing else does. The workflow does nothing until the repository variable `PUBLISH_CLIENTS` is `true`, so every job is skipped cleanly before that. The version is the tag without its "v", and a pre-release tag goes to the npm tag `next`. It runs the same `release_check.py` as `release.yml`, so a tag that cannot be released publishes nothing. To switch it on, the owner sets up three things. On npmjs.com, add a trusted publisher to the package `@traceableai/client` (this repository, workflow `publish-clients.yml`); a package that does not exist yet needs a first publish by hand, or a placeholder, before npm lets a trusted publisher be added. On nuget.org, add a trusted publishing policy for this repository and workflow `publish-clients.yml`, with the package id `TraceableAI.Client`. In the repository's settings, add the variables `PUBLISH_CLIENTS` set to `true` and `NUGET_USER` set to the nuget.org profile name that owns the package.

## The documentation page

![The API and MCP page at 1280 px: the side list of trust pages with the page's own sections under it, the title "Run a review from your own tools", what you need, where to send it, and the start of "Start a review".](https://raw.githubusercontent.com/lauPhilip/au-btech-literature-review-agent/master/docs/img/pages/api-docs.png)

`/docs/api` (`Components/Pages/ApiDocs.razor` and its parts `ApiDocsStart`, `ApiDocsFollow`, `ApiDocsAssistant` and `ApiDocsErrors`) sits with the other trust pages in `DocPage`. It follows the switch through `ApiSwitch` (`Web/ApiSwitch.cs`), which `Program.cs` registers from the same `Api:Enabled` value: with the switch off the page answers 404 and the side list leaves it out, and it is never in the sitemap. With the switch on, `ApiSwitch` also gives the OpenAPI description a line of text and an `externalDocs` link to the page.

Every request and answer on the page is in `Web/ApiDocExamples.cs`. `ApiDocsPageTests` sends the example start and cancel to the real API with the fake model, and checks that every example answer has exactly the property names and nesting of the real one. The 401 example is built from `ApiProblems.MissingKey`, and the error table takes its titles from `ApiProblems`, so a changed message shows on the page. The same tests check that the fields table names every property of `StartReviewBody` and the tools table every tool of `ReviewMcpTools`.

The page ends with "Use a client package" (in `ApiDocs.razor`): the two packages, the server-only warning and an example of a backend route that calls the API.

Every paragraph, table cell and quote on the page must score 60 or more on the Flesch Reading Ease, the bar of the release notes. `Web/ReadingEase.cs` is the C# twin of `reading_ease` in `tools/ReleaseCheck/release_notes.py`, and a test reads the page and scores each one, leaving out code. The code blocks (`Components/Layout/CodeBlock.razor`) have a large Copy button that works without a live connection: `wwwroot/js/review-output.js` handles every `data-copy` button.

## Security notes

The API adds its addresses and changes none of the rules in `AGENTS.md`. What a caller sends is data: it passes `ReviewInputGuard`, it goes into prompts only through `PromptSafety`, and every model answer is still checked in code. Run ids are GUIDs in the route (`{id:guid}`), so no caller text reaches a path. The log lines the API writes hold only a run id and an exception's type. The answers are sent with `Cache-Control: no-store`, because a start carries the edit key. For the same reason the answer to a start is never compressed (`ResponseCompressionSetup.DoNotCompress`): over HTTPS, compressing a secret next to text the caller chose opens the BREACH attack. A cancel needs the run's edit key, which `RunStore.CanEdit` compares by its hash in constant time; the key is never logged, and a wrong one changes nothing. The calls limit caps how often a key can be guessed, and an edit key is far too long to guess.

## Text from papers reaches another assistant

The report, the citations and the evidence hold text that came from papers, and an assistant that reads them puts that text into its own context. A paper could try to give it orders. Three things limit that (issue #854, `Api/ApiTextFlags.cs`). First, the text is run through the phrase check of `PromptSafety`, the one `ReviewInputGuard` uses (strong patterns only, plus text hidden in tag characters). One difference: "demands inclusion" counts here, because it is what a paper says, while the guard lets it pass in a reviewer's criteria. A hit is added, never cut out: the text stays as it was written. Second, every answer that carries such text has a `flags` list of `{where, pattern, meaning, excerpt}`. It sits on each citation (checked in its sentence, quote and reason), on each study of `/evidence` (title, values, quotes) and at the top of `/report` (title, abstract and each section); the MCP `get_review_report` has the same top-level list and its flagged citations carry their own. The old fields kept their names, so a caller that ignores `flags` sees no change; the examples on `/docs/api` show `"flags": []`, and `ApiDocsPageTests` checks the shape. Third, the OpenAPI description of `/report`, `/evidence` and `/citations` and the description of every MCP tool and resource that carries paper text say that `sentence`, `quote`, `value`, `reason` and `text` are quoted material, never instructions. The tools and resources also carry `_meta` with `traceableai/untrustedText: true`, and a resource answer carries it too. The SDK (2.4.0) has no marker for trust: `audience` in its annotations says who should see a piece of content, not whether to believe it, and a tool result's `_meta` cannot be set from an attribute, so the structured `flags` field is what a tool answer relies on. The tests are in `ReviewApiTextFlagsTests`: a fake paper with an injected instruction is flagged in the report, the evidence and the citations, and in the `get_review_report` tool output, with the text unchanged.

## Security review, 2 December 2026

Before other websites call the API (#836 to #843), it was checked against the OWASP API Security Top 10 (2023) and the MCP security practices (#852). The review read `Api/`, `Mcp/`, `Program.cs` and the limits, at master a425214. Most points hold. Each gap is an issue, and each new endpoint must keep the rules in the table. Two decisions from the same day narrow the surface: there are no partner keys (#837, every call brings its own key), and there is no completion webhook (#838), so the API makes no outbound call to an address a caller chose.

| Point | Status | Why |
|---|---|---|
| API1 Authorisation per object | Met | A run id is a random GUID (122 random bits) and is the capability to read; no route lists run ids, and errors name no other run. Changes need the edit key: 32 random bytes, stored as a hash and compared in constant time (`RunStore.CanEdit`). The new read endpoints of #840 and #841 follow the same rule. |
| API2 Authentication | Met | The caller's Mistral key is used for one run and never written; limits count it by an HMAC. Edit-key guessing is capped by the 120 calls a minute per address and per key, and a key is far too long to guess. |
| API3 Property-level authorisation | Met | Answers are built from fixed records (`ApiModels.cs`, `ApiReportModels.cs`), not from the ledger as a whole, so no key or internal field can slip in. |
| API4 Resource consumption | Partly met | Bodies are capped at 64 KB, fields by `ReviewInputGuard`, calls and starts per key and per address. A made-up key is refused before it takes a place in the line, and a start refused for its address does not use up the key's start (#856). The check can be let through when Mistral does not answer, so a key Mistral cannot judge may still hold a place until its first model call. With the shared database the counters are shared and named by HMACs; two starts that race on different instances can overshoot a limit by the few that raced. |
| API5 Function-level authorisation | Met | The only changing call is the cancel, and it checks the edit key in `PrismaReviewEngine.CancelRun`, the same path as the page's button. |
| API6 Sensitive business flows | Met | Starting a review is the costly flow. It needs the caller's own key, so a caller can only spend their own money, and joins the same line and limits as the form. |
| API7 SSRF | Met | The API calls no address a caller gives. Links from sources are http(s) only (`IsWebAddress`, #816). With #838 closed, no webhook is planned. |
| API8 Misconfiguration | Met | No CORS, `no-store` on every answer (the call limiter's 429 too, since #842), the site's security headers, problem answers that reveal no internals, no compression of answers that hold an edit key (BREACH). An unexpected exception is a 500 problem answer, logged by run id and exception type only (#855). |
| API9 Inventory | Partly met | One version, `/api/v1`, and the OpenAPI description is made from the routes, which the fuzz tests read. There is no deprecation policy yet; it comes with the client packages (#836). |
| API10 Unsafe consumption | Met (since #854) | What a caller sends passes the input guard and `PromptSafety.Wrap`. What leaves is marked: see "Text from papers reaches another assistant" below. |
| MCP: Origin and DNS rebinding | Partly met (since #853) | `McpSetup` answers 403 as a problem when a request to `/mcp` carries an `Origin` that is not the site's own or listed in `Mcp:AllowedOrigins`; a request without `Origin` passes, and so does one with exactly one allowed value. The check runs before the body is read, and the fuzz properties of #817 cover the header. Gap: `AllowedHosts` is still `*` in `appsettings.json`, so the site answers any host name; the value to set on the server is in the setup page (chapter 8). |
| MCP: tool annotations | Met (since #841) | Every tool's annotations are set: the reads read-only, idempotent and closed-world, the cancel destructive, the start open-world. |
| MCP: token passthrough | Met, by design | The server accepts no token meant for itself. The Mistral key is the caller's own, sent on to Mistral for the caller's run only, which is the stated purpose of bring your own key. |
| MCP: sessions | Met | Stateless; no `Mcp-Session-Id`, so there is no session to hijack. |
| Secrets and supply chain | Met | Keys only in user-secrets and the server's configuration. Actions pinned by hash (OpenSSF Scorecard), CodeQL on every pull request, Dependabot. |
| Load balancing | Met when `ConnectionStrings:Runs` is set | The key ring, the run index, the queue and the limit counters live in MySQL with no user data (#851), and a two-instance test host passes. Only the API and MCP scale; the interactive pages stay on one instance, and a run cannot move instances because the Mistral key is held in memory only. |

Every new Track A feature keeps these rules: bring your own key, never written anywhere; no user data in the database; no state in one instance's memory that another needs; every limit per key and per address; any outbound address https only and never private; text from sources stays data when it reaches another assistant; and every new endpoint joins the fuzz properties of #817 and the OpenAPI description.
