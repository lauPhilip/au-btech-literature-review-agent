# 10. Limits against overload and abuse

TraceableAI runs as one process on shared hosting, with no proxy in front of it. So everything that keeps a crowd or a bot from breaking the site lives in the app itself. This page explains those limits: how many requests and actions one network address may make, how live connections and uploads are capped, the hidden field that stops simple form bots, and what is logged when something is refused. The free quota and the one fair line that every review waits in are on the [operations page](17-operations-and-deployment.md#limits-quota-slots-cache). The page ends with the options for a CAPTCHA, which the site does not use today.

## One address, many kinds of request

Every limit counts per client address. `RunQuotaService.NormalizeClientAddress` cleans the address first. An IPv4-mapped address becomes plain IPv4. An IPv6 address is cut to its /64, because one household or phone gets a whole /64 and could rotate within it. The address is the one the forwarded-headers set-up trusts, so a visitor cannot choose their own with `X-Forwarded-For`.

The server itself is not limited. A request from a loopback address, or with no address at all, is a health probe or a test, not a visitor.

The numbers are generous on purpose. A class on a campus network often reaches the site from one address, and thirty students opening the site at once must not be refused. A bot hammering the site from one address goes far above them.

## Plain HTTP requests

`Web/SiteRateLimits.cs` adds ASP.NET Core rate limiting to every address of the site. It is one global limiter, split by kind of request and by address. The API and the MCP server have their own limiter as well (`ApiEndpoints.AddReviewApi`, 120 calls a minute per address and per key), chained after the site's.

| Kind | Addresses | Default limit per address | Setting |
|---|---|---|---|
| Pages | Every page, and anything not listed below | 300 a minute | `Site:Limits:PagesPerMinute` |
| Static files | `/_framework`, `/_content`, and files such as `.css`, `.js`, fonts and images | 1,200 a minute | `Site:Limits:StaticFilesPerMinute` |
| Downloads | `/api/workspace/{id}/...` (archive, references, protocol, `main.tex`, report) and the Metrics files (`/metrics/runs.csv`, `runs.json`, `stages.csv`) | 20 a minute | `Site:Limits:DownloadsPerMinute` |
| Probes | `/health`, `/robots.txt`, `/sitemap.xml`, `/.well-known/` | 30 a minute | `Site:Limits:ProbesPerMinute` |
| New live connections | `/_blazor/negotiate` | 120 a minute | `Site:Limits:ConnectionsPerMinute` |
| Open live connections | `/_blazor` (a circuit's WebSocket) | 50 at once | `Site:Limits:OpenConnectionsPerClient` |

A refused request gets 429 Too Many Requests, a `Retry-After` header in seconds and one short line of plain text. A refused live connection is refused the same way, and the browser's reconnect banner offers to try again.

Every request body is capped at `Site:Limits:MaxRequestBodyKb` (1,024 KB). A body that says it is larger is refused with 413 before it is read. For a body without a stated length, the server's own limit is lowered to the same size (IIS in-process would allow 30 MB). The API's start call still allows only 64 KB. A file upload on `/verify` travels over the live connection in small pieces, so the body cap does not touch it.

The developer token (`Quota:AdminToken`) lifts the run quota on the New review form, and through the API it lets a start use the server's keys ([page 9](09-api-and-mcp.md#starting-a-review-and-following-it)). It does not lift any limit on this page: an API start with the token counts against `Quota:OwnKeyRunsPerHour` like a key's, and its calls against the API's 120 a minute per address. Rotating it means changing that one setting on the server and the secret of whatever script uses it.

## Live connections

A Blazor Server page keeps a live connection, called a circuit, with its state on the server. `SiteRateLimits.LimitCircuits` and `LimitHub` set the circuit options in code, so they are on file.

| Option | Value |
|---|---|
| How long a disconnected circuit is kept for a reconnect | 3 minutes |
| How many disconnected circuits are kept | 50 (Blazor's default is 100), oldest dropped first |
| Render batches that may wait for the browser | 10 |
| Time-out for a call into the browser | 1 minute |
| Largest message from the browser | 32 KB |
| Calls one circuit runs at a time | 1 |

With the cap of 50 open connections per address, one address holds at most 50 circuits.

## Actions that cost money

Some actions run over the live connection, which the HTTP limiter never sees. Most of them call the model. `Web/ActionLimiter.cs` counts them per address and per hour, in memory. Reloading the page does not reset the count.

| Action | Where | Default per address per hour |
|---|---|---|
| `start-review` | Start review on the form; Start the review and Continue on the multivocal pages | 20 |
| `propose-strings` | Propose search strings, on both forms | 30 |
| `count-matches` | "Check matches" under Search strings on the review form, which asks every selected database once for each string (issue #1385) | 20 |
| `recheck` | Check again on Review Output (on top of five per run) | 30 |
| `editor-check` | "Check and save" in the report's checked editor, for a sentence that cites a study (`SpecMatrix.Edits.cs`); the refusal shows in the edit box | 60 |
| `verify-upload` | Checking an archive on `/verify` | 20 |
| `gallery-submit` | "Yes, add it" when adding a report to the gallery (`GalleryOffer.razor`), which copies the run's report files | 5 |

`Site:ActionsPerHour` overrides any of these, for example `"Site": { "ActionsPerHour": { "propose-strings": 10 } }`. A value of 0 means no limit. A refusal says when to try again, in the same words as the quota ("Try again in 42 min.").

Starting a review is also bound by the free quota and the fair line. This limit only stops an address that keeps trying. A page that could not learn its address passes "unknown", and every such circuit shares one count (`ActionLimiter.UnknownAddress`). Losing the address is therefore no way around the limits.

## Uploads

`/verify` checks an uploaded run archive. One check may unpack up to 400 MB, and the process is 32-bit. So `Web/ArchiveUpload.cs` lets only one check run at a time across the whole site. A second visitor is asked to try again in a minute.

The file must be named `.zip`, be at most 200 MB, be at least 22 bytes (the size of a zip's end record) and start with the bytes of a zip file. It is copied to a temporary file, not to memory, and the file is deleted when the check ends.

## The hidden field

Both forms that start a review carry a field no person sees: `Components/Layout/Honeypot.razor`, labelled "Leave this field empty". It is hidden on screen (`sr-only`), from screen readers (`aria-hidden`) and from the keyboard (`tabindex="-1"`). It needs no script, so the Content-Security-Policy is untouched.

A bot that fills every field fills this one too. The page then refuses the start with "The tool is busy; try again later." and logs it. This happens before the start is counted, before the line is joined and before the quota is touched. The field stops simple form bots only. A bot written for this site would leave it empty.

## What is logged

A refusal writes one warning line, at most once a minute per kind and address, so a flood of refusals cannot flood the log. A line looks like this: "Refused probes from one address over its limit (fingerprint d6581aaf68)."

The fingerprint is an HMAC of the address. Its key is made new on every start of the app, unless `Limits:HmacSecret` gives one key shared by every instance ([page 17](17-operations-and-deployment.md#running-more-than-one-instance)). So lines can be matched within one run of the app, but never turned back into an address. A refused run start logs only that it was refused and how full the line is. The privacy page tells visitors what is counted, and that none of it is written to disk.

## How it is tested

`SiteRateLimitTests` sends 100 requests to `/health` from one address at once, through the real app, with the probe limit at 30. Thirty are answered and 70 get 429 with `Retry-After`, in about 0.4 s. Right after, another address, the loopback address and a request without an address are all answered. And 31 requests from 31 addresses in one IPv6 /64 share one count. The fair line's own load test (`RunQueueTests`) is on the operations page.

## A CAPTCHA, if one is ever needed

Nothing on the site asks a visitor to prove they are human. If bots get past the limits above, three options are open. Each needs Lau's decision.

| Option | What it stops | Cost and changes |
|---|---|---|
| A self-hosted proof of work, such as ALTCHA | Bots that start many reviews or proposals cheaply: each start costs the browser a second or so of computing | Free and open source, no third party, no cookie. The script is served from the site; its CSP build needs no `blob:` worker, otherwise `worker-src 'self' blob:` is needed. Needs a server-side check in C# and the widget on the two start forms. It slows a determined bot but does not stop it |
| Cloudflare Turnstile | Most automated starts, using Cloudflare's signals about the browser | Free. Loads a script and a frame from `challenges.cloudflare.com`, so the CSP must allow that host for `script-src` and `frame-src`. The privacy page must say that Cloudflare sees the visitor's address and browser |
| Cloudflare in front of the whole site | Floods and bots at the network edge, before they reach the server, with rules for rate limits and bot scores | A free plan is possible. The domain's DNS moves to Cloudflare, which then sees all traffic (privacy page). The forwarded-headers set-up must trust Cloudflare's address ranges as known networks, which `Program.cs` does not read yet (`ReverseProxy:KnownProxies` takes single addresses), so that the real visitor address reaches the limits. WebSockets must stay on |
