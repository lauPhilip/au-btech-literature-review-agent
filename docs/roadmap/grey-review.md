# The grey literature review as a lean web review

On 9 December 2026 Lau found that the Grey Literature Review card felt too close to the full multivocal review of Garousi et al. (2019), when it is meant to search the internet and review what it finds. This note is the plan for turning the card into a lean web review. It was agreed on the same day (decision [0026](../decisions/0026-lean-grey-review.md)). W-1 (the Tavily source), W-2 (the plan and its one-screen form at `/web-review`, Development only), W-3 (search and one screening in one step, then page snapshots), W-4 (findings with quotes checked against each snapshot, then themes) and W-5 (the short report on the shared output page, every citation checked against its page, with BibTeX and RIS) are built. Of W-6, the wiki, the privacy page and the model card are done (#1414); a real run read by hand and the switch of the grey card are left.

## Why it changes

Today the grey card is the multivocal module with the formal pool switched off ([review-modules.md](review-modules.md), section 2). It therefore runs every step of Garousi's method: a planning form in five steps with prompts numbered after the guidelines (G2 to G8), two screenings, the quality checklist of Table 7 with a cut-off at 10 of 20 points, a systematic map, a practitioner summary, an automated peer review and a LaTeX paper. It also does not search the open web. It searches five free sources (GitHub, Stack Exchange, Hacker News, Zenodo and OpenAlex), so a page on a company blog or a standards body's site is never found.

A person who picks "grey literature" wants something lighter: a question, a web search, and a short, honest account of what the web says, with every claim traceable to the page it came from. Garousi's method stays in the app, on the Multivocal Literature Review card, for those who need both pools and the full method.

## What the lean review does

A run has six steps. The person sees the search strings before anything runs, and every step writes its file to the run folder, as every module must.

| Step | What happens | What is kept on file |
|---|---|---|
| Plan | One screen: the question, an optional date range, sites to include or leave out, and how many results to keep. The model proposes three to five search strings, which the person can edit. | The plan and its fingerprint, written in code (no form step for the protocol) |
| Search | Each string is sent to the Tavily search API. Duplicates are merged by address. | A note per search with its string, time, request id and the addresses found (Tavily's answer itself may not be kept); every hit and why it was kept or merged |
| Screen | Each hit is screened once against the question, from its title and Tavily's snippet. | The decision and reason for every hit |
| Read | Each kept page is fetched politely by the existing page fetcher (robots.txt, pacing) and its readable text is kept as a snapshot. | The snapshot's SHA-256 and the date it was read; a page that cannot be read is recorded with the reason |
| Findings | The model lists what each page says about the question. Every finding carries a verbatim quote, checked in code against the snapshot; a finding without a matching quote is dropped and counted. | Every finding with its quote, and every rejected one |
| Write and check | Findings are grouped into themes, and a short report answers the question theme by theme. Every citation is checked against its page and repaired or removed, with the shared grounding service. | The report, every citation verdict and every repair |

Each source gets a plain label in place of a quality score: its kind (blog, documentation, news, forum, report, repository and so on) and its date, both shown beside every citation. Nothing is left out for a low score; a reader judges the source from what is shown.

## What it keeps and what it drops

It keeps every rule of AGENTS.md: model output is validated in code, every value from a source has a verbatim quote, the method text and counts are written in code from the files, every decision is on file, and page text is passed to the model as data. It keeps the page snapshots, the citation check and repair, BibTeX and RIS exports and the verifiable archive.

It drops the G-numbered planning prompts, the "existing reviews" and audience questions, the second screening and its agreement figures, the Table 7 checklist and its cut-off, the systematic map, the practitioner summary, the automated peer review and the LaTeX paper. A run planned before this change keeps its plan, opens on the pages it was made with, and is not changed.

## The output

The output is a short web report in the shared report style ([report-style canvas](https://claude.ai/artifact/6yizmdEijMo6ecF2Ju8U12)): a title, the question, a method paragraph written in code (what was searched, when, how many hits, how many were kept and read, how many findings were rejected), one section per theme, and a list of sources. Every citation opens the quote it rests on. The sources table gives each page's title, site, kind, date and when it was read. BibTeX, RIS and the archive are downloads beside it. The paper page of the multivocal review is not used.

## How it relates to the multivocal review

The two cards stay in the multivocal module, because they share the page fetcher, the screening step, the snapshots and the grounding service, and modules do not call each other. The plan names its recipe: a plan from the grey card runs the lean recipe, a plan from the multivocal card runs Garousi's method with both pools. Tavily becomes one more grey source behind `IGreySource`, so the multivocal review can use it too once the full review is switched on.

## Tavily

Tavily is a search API built for AI agents. The run calls `POST https://api.tavily.com/search` once per search string with `search_depth: basic` (one credit), at most 20 hits, no answer and no page text, and the plan's dates and sites as `start_date`, `end_date`, `include_domains` and `exclude_domains`. The free plan gives 1,000 credits a month and pay-as-you-go costs $0.008 a credit, so a run of three to five strings costs three to five credits. The plan starts with three strings and allows at most five, and the run counts the credits it used.

Tavily's API agreement forbids storing its output. A run therefore keeps none of it: in place of the raw answer it keeps a note written in code with the search string, when it ran, Tavily's request id and the address of each hit in Tavily's order. The title and snippet are used in memory to screen a hit and are then dropped; the source's title and text come from the run's own snapshot of the page, which is read politely as today (robots.txt, pacing). Lau chose this on 9 December 2026 over a search engine whose terms allow keeping results. The method text says that the search engine's answers are not kept and why.

The key lives in the server's configuration as `Tavily:ApiKey` (the environment variable `Tavily__ApiKey`) and in user-secrets locally, never in the repository. The privacy page and the model card list Tavily among the services that receive data (the search strings and dates only).

## Order of work

Each row is one pull request, built and checked in Development before the next starts. The grey card shows the lean review only once the last row is done; until then it stays as it is in production.

| Step | Pull request | Main files |
|---|---|---|
| W-1 | Tavily as a grey source, with its key from configuration and its raw answers kept | `Modules/Multivocal/GreySources/` |
| W-2 | The lean plan: one-screen form, search strings shown and editable, the recipe named in the plan | `Plan/`, `Pages/` |
| W-3 | The lean recipe in the runner: search, single screening, read, with no quality score or map | `Run/`, `Screening/` |
| W-4 | Findings with checked quotes, and themes from them | `Extraction/`, `Synthesis/` |
| W-5 | The short report in the shared style, with citation checks, exports and archive | `Paper/`, `Pages/` |
| W-6 | Wiki, privacy page and model card; a real run checked by hand; the grey card switched to the lean review | `docs/wiki/`, `Components/Pages/` |
