# The living review: design

A living review in TraceableAI is a chain of versions of one systematic review. Version 1 is an ordinary systematic run with three more fields in its protocol: how often it is updated, what makes a new version, and when it retires. Each later version starts from the previous version's archive, searches again with the same protocol, screens only the records that are new, and writes a new paper with a section on what changed. Nothing already decided is decided again, and every version is a complete, verifiable archive of its own.

It is the "living" card on the systematic module, not a new module, as [review-modules.md](review-modules.md) plans. Lau agreed the design on 9 December 2026, with every recommendation below ([decision 0029](../decisions/0029-living-review-design.md)). Step L2 is built: the card can be previewed in Development, the form asks for the plan, the input check enforces it, and the protocol states it as PRISMA-LSR item L1. Step L3 is built: a living run's archive is listed by its manifest's own hash when it is downloaded, and an update can check a parent archive, unpack it and write the chain of earlier versions. Step L4 is built: an update searches from the previous version's year, screens only records no earlier version screened, and carries the earlier decisions, studies and extractions over; seeding its codebook from the previous version is left for later. Step L5 is built: the paper's title, version strip, "Changes in this version" section, living mode and method changes, flow counts over all versions, version history and PRISMA-LSR items are written in code, and an update that finds nothing new is a minor version with a short note; the report page shows the same parts. Version 2 of the module kit's living run is pinned as `Golden/living-main.tex`. Step L6 is built: a finished living run offers "Update this review", the living form takes the archive of the latest version when its run is gone, the privacy page names the list of living archives, the REST API and both clients start and update living reviews (`living`, `updatesRun`), and so do the MCP tools (`start_living_review`, `update_living_review`); the module kit runs a living review in two versions. The order of work is in the last section. The card stays hidden in production until a real two-version run has been read and its faults fixed.

## What the guidance asks

Three sources set the rules. Elliott et al. ([2017](https://doi.org/10.1016/j.jclinepi.2017.08.010)) define a living review as one that is continually updated as new evidence appears. The [Cochrane guidance for living systematic reviews (2019)](https://community.cochrane.org/sites/default/files/uploads/inline-files/Transform/201912_LSR_Revised_Guidance.pdf) separates a search update (search and screen) from a review update (a new published version), and asks for a planned search frequency and a plan for retiring the review. PRISMA-LSR ([Akl et al., BMJ 2024;387:e079183](https://doi.org/10.1136/bmj-2024-079183)) adds four items to the 27 of PRISMA 2020, and asks for the version number and the word "living" in the title and the reason for the current version.

In a team, a search update costs a librarian's and two screeners' hours. In TraceableAI it costs model calls and the owner's key, so the table maps each ask to what it means here.

| Guidance | What it asks | In TraceableAI |
|---|---|---|
| PRISMA-LSR L1 | The living mode: planned search schedule, triggers for a new version, the plan for retiring | Three fields on the form, written into `protocol.md` before the first search and hashed with it |
| PRISMA-LSR L2 | Changes to the methods since the last version, and whether they were applied to studies already included | A table written in code from the two protocols and the prompt and model versions on file |
| PRISMA-LSR L3 | Studies added, studies whose eligibility changed, other results that changed | A "Changes in this version" section written in code from the two ledgers |
| PRISMA-LSR L4 | Authors and roles for each version | The owner's name if given, and the model and tool versions per version, in a version table |
| PRISMA 2020 item 1 | "Living" and the version in the title | The title line is written in code: "…: a living systematic review (version 3)" |
| PRISMA 2020 item 16a | The reason for this version | The trigger that fired, or "scheduled update", stated in code |
| Cochrane: search or review update | Not every search leads to a new paper | A search with no new include gives a short update note, not a new paper |
| Cochrane: retirement | Say when the review stops being living | A retirement rule in the protocol; the paper says when it fires |

## How an update starts, and where versions live

The owner starts each update; the server never runs one on its own. A timer on the server would need the owner's model key stored between updates, which breaks bring-your-own-key ([decision 0009](../decisions/0009-bring-your-own-key.md)) and the rule of no stored secrets. It would also spend the server's own keys on free runs nobody is watching. So the cadence chosen on the form is a plan written into the protocol: monthly, quarterly (the default), every six months or yearly. The paper and the run page show when the next update is due, and the paper says plainly if an update came late.

There are two ways to start an update, and both read the previous version.

| Way | How | For whom |
|---|---|---|
| On the site | "Update this review" on a finished living run, or its archive uploaded on the review form | Most users; one click while the run is still on the server |
| Through the API or MCP | A new run with `parent` set to the previous run id or archive, started from the caller's own scheduler (a cron job, a GitHub Action) with the caller's own key | Users who want a real schedule; the server still stores no key |

Runs are deleted 7 days after they last change, and a quarterly update comes long after that. So the archive carries a living review between versions. The update reads the previous archive and checks every file against its manifest, as `/verify` does (`Report/RunManifest.cs`). The manifest is not signed, though: someone who edits a file and recomputes every hash passes that check. So the server also keeps one small line per living version, its run id and the SHA-256 of its manifest, for as long as the review is living. The line holds no review content and no personal data, and an update accepts a parent only when its manifest hash is on that list. Signing each manifest with a server key would prove that any archive came from the site, and is a good later addition.

A living review that should be public can also go in the gallery, which already keeps numbered versions of one review at fixed addresses (`/gallery/{entry}/v/{n}`) and a DOI per version. Each new living version is then added as the next gallery version.

## What an update re-runs and what it keeps

An update re-runs what can find something new and keeps what was already decided. The previous archive already holds everything a decision rests on: the ledger (`transparent-process.json`), the extraction, the codebook, the citation audit and the source texts. The update copies these into the new run folder, marks each copied decision with the version that made it, and works only on the difference.

| Stage | In an update | Why |
|---|---|---|
| Protocol | Kept and hashed again; any change is listed as a method change (L2) | The question must stay the same for the versions to be one review |
| Search | Re-run with the same strings and sources, from the year of the last search to now | New studies can only come from here |
| Duplicates | Every new record is matched against all records of all earlier versions (DOI, then normalised title) | A record screened once is never screened again |
| Screening | Only new records, with the same second-screening rule | Earlier decisions stay on file as they were made |
| Third reading, full text, extraction, MMAT | Only new includes | Earlier values already have verified quotes |
| Retraction check | Every included study, old and new | A retracted study leaves the synthesis, and the change is reported |
| Citation chaining | New includes only, if the protocol has it on | Chaining the old includes again would only find what was found |
| Coding and themes | New studies are coded with the existing codebook; a new code is added only when none fits, and is reported | Keeps the themes comparable across versions |
| Writing | The whole paper is written again from all included studies, then checked as today | A finding can change when new evidence arrives; patching old prose would hide that |
| Certainty | Rated again per finding; a change is reported | Certainty is the point of updating |
| Citation check and repair | Every citation of the new paper | Rule 1 holds for every version |

Sources filter by publication year, not by the date a record was indexed, so a study published two years ago but indexed last month could be missed. The update therefore searches from the year of the last search, not from the update date, and the duplicate check removes what was seen before. Crossref can also filter by index date (`from-index-date`), which could close the gap for that source later; until then the paper states the weakness.

When the screening prompt or the model changed between versions, the old decisions are kept as they were made, new records are screened with the new prompt, and the change is reported in the L2 table, as Cochrane advises for method changes. The update form offers a full re-screen as a choice; it costs about as much as version 1.

## Versioning of the report

Each version is a whole paper and a whole archive, linked to the one before it by a hash. A reader can open any version alone, and anyone holding the chain can check that no version was changed after it was made.

Versions are numbered in two parts. A search update that finds no new include gives a minor version (2.1, 2.2): a one-page update note that says when the search ran, what it found and why nothing changed. A search that adds studies, a retracted study or a method change gives a major version (3, 4) with a new paper. This follows Cochrane's split between a search update and a review update, and keeps a quiet quarter from producing a paper that repeats the last one.

| Part | Where | Written by |
|---|---|---|
| Title with "a living systematic review" and the version | Front page | Code |
| Version strip: this version, its date, the previous version, the next update due | Under the masthead, the shared part planned in [design/README.md](../../design/README.md) | Code |
| Changes in this version: studies added, studies removed, findings whose certainty changed (L3) | First section after the summary | Code from the two ledgers, and one model-written paragraph on what the new studies add, citation-checked |
| Living mode: cadence, triggers, retirement rule (L1) | Methods | Code from the protocol |
| Method changes since the last version (L2) | Methods | Code |
| Flow diagram: records found in this update, and totals over all versions | Methods | Code |
| Version history: every version, its date, its reason, new includes, model and tool versions, its manifest hash (L4) | Appendix | Code |

The archive gets one new file, `living-chain.json`, listing every earlier version with its run id, date, version number and the SHA-256 of its manifest. The next update checks the parent against that hash before it reads anything, so the chain breaks visibly if any link was edited.

A living review retires on an end date, after three updates in a row with no new include, or when the owner says so. The final version says that it is retired and why.

## How the rules in AGENTS.md hold

Every rule holds per version, and the living review adds one duty: a decision carried over from an earlier version must say so. The module test kit runs a two-version fake run and checks each rule on both archives.

| Rule | How it holds | Test in the kit |
|---|---|---|
| 1. No model text unchecked | Carried-over values keep their verified quotes and source texts; every citation of the new paper is checked again | Every citation of version 2 has a verdict with a quote |
| 2. Code describes the method | The changes section, the L1 and L2 text, the version strip, the history and both flow diagrams are written in code | The changes section equals the difference of the two ledgers, with no model call |
| 3. Every decision on file | Each decision records the version that made it; `living-chain.json` is in the module's archive files | Every record in version 2 has a decision, a reason and a version |
| 4. Versioned prompts | Old decisions keep their prompt version; a changed prompt is reported | A raised `ScreeningPromptVersion` shows in the L2 table |
| 5. Text from sources and users is data | The parent archive is user input: its files are parsed with validators, and its texts pass through `PromptSafety.Wrap` | An injected instruction in a carried-over source text is ignored |
| 6. No secrets | No key is stored between updates | The archive and the chain file contain no key |
| 7. Only http(s) links | Links in carried-over records are checked again | As today |

The parent archive must pass the hash check, have its manifest hash on the server's list, parse into the known shapes, and name the systematic module and the living card in `run.json`. An archive that fails is refused before any model call, so the run is given back ([decision 0007](../decisions/0007-quota-refund.md)). Updates count against the free quota like any run.

## Shared code

Version 1 is a systematic run with three more protocol fields. An update is a systematic run that starts from a seeded ledger instead of an empty one, and the engine asks a living profile at the few points where the paths split, as the rapid review does with `RapidProfile`. There is no second engine.

| Part | Reused as it is | Changed or new | Effect on the systematic review |
|---|---|---|---|
| Card and form | The "living" card in `SystematicModule.cs`; preview by card key | `LivingProfile`; the cadence, trigger and retirement fields; "Update this review" | None |
| Parent archive | `RunManifest` checks, `ArchiveUpload` limits | Verify, check the hash list, parse, seed the new run folder | None |
| Hash list of living versions | — | A small store, a file locally and MySQL in production | None; the privacy page names it |
| Search and duplicates | `Search/`, `PaperTitle.Normalize`, `Doi.Normalize` | Match against all earlier records; year from the last search | None |
| Screening to certainty | All of it | Skip what was decided; mark each decision with its version | None |
| Coding and writing | `ThematicSynthesis`, `ReviewWriter` | Seeded codebook; the changes section | None |
| Paper | `ReviewPaper.cs`, `PrismaFlowDiagram`, the shared report style | Version strip, L1 to L4 text, version history, update note | The systematic `main.tex` golden file must not change, and a test shows it |
| Self-check | `SystematicSelfCheck.cs` | The four PRISMA-LSR rows for living runs | None |
| API and MCP | The run endpoints and queue | An optional `parent` on a new run | None |

A living rapid review is not offered for now: rapid shortcuts would compound across versions, and the card would need both standards.

## Order of work

Each step is one pull request that leaves the systematic review unchanged and the living card hidden in production.

| Step | Pull request | Main files |
|---|---|---|
| L1 | This design and its decision | `docs/roadmap/`, `docs/decisions/` |
| L2 | Preview of the living card, `LivingProfile`, and the protocol fields for cadence, triggers and retirement, with their L1 text in code | `Modules/Systematic/`, `Pipeline/`, `Report/` |
| L3 | The parent: verify an archive, the hash list of living versions, seed a new run folder, `living-chain.json` | `Runs/`, `Report/`, `Modules/Systematic/` |
| L4 | The update run: search from the last year, duplicates against all versions, screen and assess only new records, retraction check on all includes, seeded codebook | `Search/`, `Screening/`, `Synthesis/` |
| L5 | The versioned paper: title, version strip, changes section, L2 table, flow diagram, version history, the update note, PRISMA-LSR self-check rows, a golden `living-main.tex` and a wiki page | `Report/`, `Components/Paper/`, `docs/wiki/` |
| L6 | "Update this review" on the run page, `parent` on the API and MCP, the privacy page line for the hash list, and a two-version run in the module kit | `Components/`, `Web/`, `AuBtechReviewAgent.Tests/Modules/` |

Then one real two-version run on a benchmark topic, a read of both `main.tex` files and paper pages, and an issue for each fault a reader would notice, before the card's `Available` flag is switched on.
