# 19. The run folder of a multivocal review

A multivocal review reads web pages, repositories and forum posts as well as papers, so its record has to show what each page said when it was read. This page lists the files a multivocal or grey literature review keeps, how tool names are cleaned before they are counted, how the paper's numbers come from the files, how grey sources are cited, and how page snapshots are taken. It continues [page 5](05-ledger-and-archive.md), which covers the systematic run folder, the archive and the metrics store.

## The files

The module lives in `Modules/Multivocal/`. It keeps one file per step in the same kind of run folder, each written with `SafeFile` when its step ends. The step's service names its file in a constant, and `MultivocalModule.ArchiveFiles` lists the files that go into the archive. A multivocal review may also search academic databases; their records form the **formal pool**, and the web sources the **grey pool**. A grey literature review has no formal pool, so the fields marked "formal pool only" are missing from its files.

| File | Written by | What it holds |
|---|---|---|
| `run.json`, `protocol.md`, `multivocal-plan.json` | `MultivocalPlanner` | The header, the protocol with its SHA-256, and the plan it was written from |
| `multivocal-ledger.json`, `SourceResponses/` | `MultivocalSearcher` | Every search with its raw answers, the sources found with the searches that found them, the searches skipped, and the stopping rule as applied. Formal pool only: academic searches are marked `Formal`; a source found there keeps the database record as `Paper`; `FormalRemoved` lists each academic record not kept (duplicates by id, DOI or title, as in the systematic review, and records with no web address) |
| `multivocal-screening.json` | `MultivocalScreener` | Both screenings of every source, their agreement (kappa) and the reviewer's changes. Formal pool only: academic sources marked `Formal`, kappa per pool (`KappaGrey`, `KappaFormal`), and the academic prompt's version in `FormalPromptVersion` |
| `multivocal-pages.json`, `PageText/` | `MultivocalPages` | One record per page snapshot (below); the text itself is in `PageText/` |
| `multivocal-quality.json` | `MultivocalQualityAssessor` | The checklist points of every included source with their quotes, and the threshold. A grey page too long to send whole has `Passages`, such as "25 of 152 passages of the page (9,860 of 61,000 characters)" (`GreyPageText`); it is left out for a page sent whole. Formal pool only: an academic source is marked `Formal`, has the systematic review's extraction and MMAT appraisal (`Mmat`) and its `TextBasis` instead of points, and is kept whatever its appraisal; `FormalAppraisalVersion` names the appraisal's version |
| `multivocal-map.json`, `multivocal-extraction.json`, `multivocal-synthesis.json` | the mapper, extractor and synthesiser | The systematic map; every value with its quote; the work of the name rules (`NameMerges`, `OwnSourceValues`, `NotToolValues`); the themes with their findings, second placements and the values the support check left out. A grey extraction has `Passages` when its page is longer than 8,000 characters (`GreyPageText.ForExtraction`). Each finding says its pool (`Literature`) and what its quote was checked against (`EvidenceBasis`: page text, full text or abstract only). Each theme counts its grey and formal sources and says what it rests on; its mean quality is over its grey sources only. Formal pool only: an academic extraction is marked `Formal` with its `TextBasis`, and has `Passages` when its full text was too long to send whole, such as "14 of 62 passages of the full text (6,120 of 36,900 characters)" (`FormalExtractionText`); each tension says where it lies (`Between`: the state of the art against the state of the practice, or within one) |
| `references.bib`, `references.ris`, `screened.ris` | `GreyReferences` | The references, written in code after the synthesis; the paper cites by their numbers |
| `reference-enrichment.json` | `MultivocalReferenceEnrichment` | Formal pool only: the completed references of the extracted academic sources, as in the systematic review ([page 4](04-evidence-and-report.md#reference-enrichment)) |
| `reference-reality.json` | `MultivocalReferenceEnrichment` | Formal pool only: each completed reference compared in code with its record at Crossref, OpenAlex or arXiv, and the verdict ([page 16](16-citation-checks.md#reference-check)). Grey sources are not checked here |
| `mlr-paper.json`, `grounded-outline.txt`, `peer-review-feedback.json`, `citation-audit.json` | `MultivocalWriter` | The written paper, its outline and peer review, and the citation check |
| `self-check.json` | `MultivocalSelfCheck` | The paper's self-check in code, once the citations are checked ([page 15](15-paper-and-latex.md)) |
| `multivocal-report.md` | the report page | The report written in code, when opened in the browser that planned the run |
| `llm-calls.json` | `MultivocalRunner` | Every model call, labelled with its step and copied whole, reasoning effort included. Each start of the run adds its calls after the earlier ones (`MultivocalRunLog`) |
| `llm-answers.json.gz` | `MultivocalRunner`, with `llm-calls.json` | The answers the code rejected, with the problem; on a server in Development every answer, by its prompt's SHA-256 ([page 5](05-ledger-and-archive.md)). Each start adds its answers after the earlier ones |
| `run-timeline.json` | `MultivocalRunLog`, with `llm-calls.json` | Where the run's time went, from the whole call log: per stage, and the critical path ([page 5](05-ledger-and-archive.md#the-metrics-store)) |
| `progress-step.json` | `MultivocalRunner`, through `RunStepFile.Save(folder, step, memory)` | The step begun last (such as "Extracting") and the server's memory then. `run.json` already says where a run stopped; this adds the memory, so a stop with the server leaves a trace |
| `run-metrics.json` | `MultivocalWriter.WriteMetricsAsync` | The run's figures with the setting `Module = multivocal`, also added to the metrics store, which returns them apart from the systematic runs |

The rules below act when their step runs. A run that passed that step before a rule existed keeps what it stored.

## Running a review again from a step

A whole run takes hours, which makes a change to a late step slow to try. Where the multivocal module is a preview (Development), the Progress tab of a run that is not running offers "Run again from a step" to the browser that planned it. `MultivocalRunCopy` copies the run into a new run with its own id and edit key, and the runner starts the copy at the chosen step: screening, quality scoring, the map, extraction, synthesis, or writing and the citation check. A step can be chosen once the run has reached it.

The copy keeps the files of every step before the chosen one, the kept page texts and full texts, and the reviewer's notes, so nothing is searched or fetched again. It drops the chosen step's files and those of every later step, and starts its call log, timeline, metrics and kept answers empty, so they show what the rerun cost. Its plan file gets the new run id. The protocol and the earlier steps' files keep the source run's id, since they were made there, and `run-copy.json` names the source run, the stage it had reached and the step chosen. The source run is not changed, so the two papers can be compared. Production never offers this, since the module is not a preview there.

## One name per tool

Sources spell the same tool in different ways, and the map counts values, so names are cleaned after the extraction and before anything is counted. Two classes do this for every open attribute, and every value they touch is on file.

`ToolNameRules` runs first, with three rules. It splits a value of a multiple open attribute that lists names at ", ", "; ", " and ", " or ", " / ", " + " and " & " outside brackets, each name keeping the value's quote (`SplitValues`); a list with a part of more than six words reads as a phrase and stays whole. For matching, it ignores a trailing generic word (server, toolkit, framework, library, platform, tool, system, -based), so "MCP-based systems" matches MCP while "Playwright MCP server" and "Claude Code SDK" stay tools of their own. And where an attribute's name or description asks for tools, frameworks, libraries, platforms or software, and its name does not ask for models or languages, it moves values that are not tools to the slot's `NotATool` list and to `NotToolValues` with the reason: a language model (a known family such as GPT, Llama, Claude, Gemini or Qwen followed only by versions, sizes and variants, so "Gemini CLI" and "Claude Code" stay tools), a programming language, a method (RAG, ReAct, MCTS and a few more), a general term ("LLMs", "agents") or a web address. The word lists are short and in the code, and `NameRules` records their version (`tool-names-v1`). The extraction prompts (`grey-extraction-v4`, `formal-extraction-v4`) also ask for one name per value and no models, languages or methods.

`OpenNameMerger` then merges names where rules in code match: case, punctuation, spaces, hyphens and underscores are ignored, and "X (Y)" matches both X and Y. Nothing else is merged, so "Agent" and "Agent Skills" stay apart. The spelling most sources use is kept; on a tie, the one with fewer hyphens, then the longer. A value naming one of the review's own included sources (its title, or a repository's name without its owner) moves to the attribute's `OwnSource` list and is never counted.

The results are shown under the counts on the Map tab. The data appendix's note to the map counts lists every merge, split and value left out, and the method states the rules with how many values each touched.

## The written paper and its numbers

`mlr-paper.json` keeps the results in question order, each with a kind:

| Kind | What it is |
|---|---|
| `theme` | A section the model wrote from one theme's findings, checked against the kept pages |
| `code` | An answer counted in code, for a question about frequency or existence, or a sentence in code for a question with no theme |
| `unwritten` | A theme whose section the model could not write, because its answer failed the checks twice |

An unwritten theme stays in its place, with a sentence in code saying so and what the theme rests on, so no theme drops out unseen; the reason is in `Notes`. It is not sent to the citation check, and the opening of the results and the abstract's facts count only the sections that were written. Its quotations are in the data appendix, where each theme shows each of its values once before any is repeated, so a theme that shares a value with another still shows its own.

A question about frequency or existence is answered by counting in code, so the synthesis forms no themes for it and spends no naming or placement calls. An older `multivocal-synthesis.json` may still hold such themes; the paper never shows them, so the flow figure, the method, the guideline table, the data appendix, the abstract's facts and the line under the title count only the other questions' themes (`MultivocalPaperParts.ShownThemes`), and the second placement's agreement is reported for those questions only. The Themes tab of the run view still lists every theme on file.

The paper is rendered from the run's files each time it is shown, so its counts and provenance come from those files. Each arm of the two-pool flow has a box for sources kept but not extracted ("Could not be extracted"), and the funnel on the run view and the paper page has a row for them, so each column adds up. The method gives each reason why academic sources could not be appraised once, with how many it covers. A theme on academic sources only has no outlet tiers and no Table 7 points, and its note, the data appendix and the Themes tab say so; wherever a theme also has academic sources, the appendix says "of the grey sources". The paper page's citation card counts the citations checked as the line under the title and the check note do, and names the removed ones apart ("1283 citations checked against the sources, and 136 removed"). A theme note stored in an older `mlr-paper.json` keeps its text.

The declarations name the version of TraceableAI that wrote the paper, not the server's version that shows it. `mlr-paper.json` records it as `AppVersion`; an older paper takes it from `run-metrics.json` or `llm-calls.json` (`MultivocalWriter.RecordedVersion`), and a run that records none says so. The data appendix's line on the language model comes from `MultivocalPaper.ModelsLine`, in the words of the AI-use statement. With one model it names it. When `Llm:FastModel` took the screenings or the citation checks, it says which model answered which, and that the main model did every other step. The screenings' model is read from `multivocal-screening.json` and the citation checks' from `mlr-paper.json`, so before the paper is written the line names only the screenings' model beside the main one.

## References of grey sources

`GreyReferences` writes every reference in code, and `GreyReferencesPinTests` pins a grey source's reference byte for byte. A code repository is cited by the year it was created (`created_at`), and its last push is given as "last updated" in the reference line, the BibTeX note and an RIS `N1` line; runs searched before this keep the date they stored.

A grey source's producer is never a web address (`GreyProducer`). It is the producer the search gave; else the account in a GitHub, GitLab, Codeberg or Bitbucket address, or the user of a GitHub Pages site; else the organisation behind a known publisher's site ("www.anthropic.com" is Anthropic, "developers.googleblog.com" Google). A Hacker News "Show HN" story gives its poster as producer, as it shows the poster's own work; any other link post has none. With no producer, the reference follows APA's rule for a work with no author, "Title. (2025). *site*. address", and the BibTeX and RIS records have no author.

An academic source of the formal pool is cited as the systematic review cites a study (`GreyReferences.Formal.cs`), completed by `reference-enrichment.json` where it has the source: its APA line from `ApaCitationBuilder` and its BibTeX and RIS records from `BibliographyExporter`, numbered as in the source repository and tagged "formal literature". One that rests on its abstract alone says so in its line, its BibTeX note and an RIS `N1`. The methods text counts the enrichment from the same file.

## Page snapshots

A grey source is cited for what its page says, so the review keeps the text of each page it reads. `PageFetcher` fetches only pages the run's own searches found, under these rules:

| Rule | Detail |
|---|---|
| robots.txt first | Read for the product token `TraceableAI` (RFC 9309). A missing file allows everything; a server error or an unreadable file allows nothing |
| Pacing | At least one second between requests to a site, or longer for a `Crawl-delay`; a site asking for more than 30 seconds is skipped |
| Limits | No sign-in pages, nothing over 10 MB, public addresses only. A page must arrive within 90 seconds of its request (`PageFetcher.DefaultDeadline`; the wait for the site's turn does not count), so a server sending a byte at a time cannot hold a run up |
| Sharing | One fetcher serves every run. A robots.txt that was read is kept for 24 hours; one that could not be read (server error, no answer, too slow) closes its site for 10 minutes, then is read again. Parallel requests to one site share one read |

The quality step first keeps the pages of all included sources, up to 16 at a time across sites (each site still paced), and only then asks the model, so a model slot never waits on the network. Each run has its own lock on its pages file, so one run never waits on another's pages. A source whose page could not be kept is "Not assessed", with the reason in `multivocal-quality.json` and on its quality card: the robots.txt rule or a failed robots.txt read, a sign-in, the site's answer (such as 404 or 403), more than 10 MB, a type that is not a web page, text or PDF, no readable text, too many redirects, a long Crawl-delay, the deadline, or a network error. A source whose model call failed says that instead.

Each record in `multivocal-pages.json` holds the address after redirects, the access date, the SHA-256 of the text and a Wayback Machine link, or why the page was not fetched. Phrases that read like instructions are in `InjectionFlags`, and text a reader could not see, which is taken out, is counted in `HiddenText`; both are left out when empty. A formal source's text is its open full text (the PDFs stay in `FullText/`, outside the archive) or its abstract; its record says which (`TextBasis`) and where the full text came from (`FullTextSource`), and has no Wayback link.

The main text (HTML, plain text or PDF) stays in `PageText/` for the run's lifetime, so the quality checklist, the extraction and the citation check can be repeated against exactly the text that was read. The clean-up deletes it with the run folder after `Runs:RetentionDays`. The archive holds `multivocal-pages.json` but not `PageText/`: the address, access date, SHA-256 of the text, the quoted passages and a link to the Wayback Machine's capture nearest the access date, built in code without requesting a capture. Anyone with the archive can check a quote against the archived page, and anyone with the run against the kept text, without the archive passing on other people's pages. The privacy page says the same in plain words.

### Stack Exchange questions come from the API

Stack Overflow refuses automated page requests with 403, so a source the Stack Exchange search found is never fetched as a page (`MultivocalPages.StackExchangeQuestion`: its id is `stackexchange:<question id>` and its site is the host it came from). `MultivocalPages.KeepStackExchangeAsync` asks the API, through `StackExchangeText`, for the questions (`/2.3/questions/{ids}?filter=withbody`) and their answers (`/2.3/questions/{ids}/answers?filter=withbody&sort=votes`, up to 10 pages), up to 100 questions a request, one site at a time. It waits out the API's `backoff`, sends nothing more once `quota_remaining` reaches 0, and gives up on a backoff longer than five minutes. A refusal, a used-up quota or a deleted question becomes the snapshot's `NotKept` reason. The quality step keeps all included questions this way before it fetches any page, and "Keep page text" on a question does the same for one. The search takes no API key yet, so neither does this (`StackExchangeText` accepts one).

The kept text has a fixed layout, so the same API answer always gives the same text and SHA-256:

| Line | What it holds |
|---|---|
| `Question: <title>` | The question's title, decoded |
| the question's body | Read by `PageText.Read` like a page: hidden parts and invisible characters are taken out and counted in `HiddenText`, and the text is scanned for instruction-like phrases |
| `Answer 1 of N (score S, accepted)` | Each answer, best voted first (ties by answer id), "accepted" on the accepted one only, then its body read the same way |

The snapshot records its text basis ("Stack Exchange API: question and N answers") and the raw API answers in `ApiResponses`, each saved as `PageText/stackexchange-<sha>.json` with its SHA-256. `Attribution` keeps each post's author, author link, post link and licence (CC BY-SA, as the API names it), as the licence asks. Like page text, the raw answers stay in the run folder; the archive has their fingerprints and the attribution. The source's address, reference and Wayback link stay the question's page, and the Sources tab says the text came from the API, with its authors. Table 7, the extraction and the quote and citation checks then read the kept text as they read any page.

## Replaying recorded answers

A multivocal run on a development server keeps every model answer in `llm-answers.json.gz`, keyed by the SHA-256 of its prompt (`MultivocalRunner.KeepAllAnswers`, decision 0022). When a run folder also holds `replay-answers.json.gz`, a file of the same shape from another run, the runner puts `ReplayChatCompletionService` between its recording service and the model. A prompt that the recorded run asked is answered from the file, in the order it was answered there; only a prompt that changed goes to the model. So when a step's prompt is changed and the run is started again from that step, only the calls that changed cost anything. The recording service still logs every call, so the run's call log and kept answers stay whole, and the code validates a replayed answer as it does any other.

The tests use the same service without a live model, where a changed prompt fails at once with `ReplayMissException`. `MultivocalReplayTests` records a whole run of the module kit's fake review, runs it again from the synthesis with its own answers, and checks that the model is never asked and the paper comes out the same. Real runs are not committed as fixtures, because their kept page texts are other people's work.

## The lean web review's plan

The Grey Literature Review card is becoming a lean web review through Tavily (decision 0026, [docs/roadmap/grey-review.md](../roadmap/grey-review.md)); its code is in `Modules/Multivocal/Web/`. While it is built, its form opens at `/web-review` only where the multivocal module is in preview (Development), and the grey card in production keeps Garousi's method. The form is one screen: the question, up to five search strings, the dates, the sites to search only or leave out, and the hits kept per string (5 to 20). "Propose strings" asks the model for three plain-language strings (`WebStringProposer`), checked in code for their count, length, repeats, search operators and instruction-like text; the person can edit them. The form says how many searches the run will send, because each costs one Tavily credit.

Planning writes `run.json` (card `grey`), `protocol.md` (`WebProtocolText`, written in code) and `web-plan.json` (`WebReviewPlanner`: the plan, its recipe `web` and the protocol's SHA-256), in that order and before any search. A run is a web run when its folder holds `web-plan.json`; a run planned with Garousi's method holds `multivocal-plan.json` instead and is unchanged. The protocol names each search string and whether the model proposed it, the proposals not used, the dates and sites, and what is kept of Tavily's answers: only the search string, the time, the request id and the hit addresses, as Tavily's terms forbid keeping more. Running a planned web run is the next step (W-3).
