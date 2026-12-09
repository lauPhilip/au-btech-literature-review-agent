# 2. The review pipeline

A systematic review is one method: `PrismaReviewEngine.RunReviewAsync(runId, request)` in `Pipeline/PrismaReviewEngine.cs`. It is short, and it is the best way into the code, because every other part of the engine is a step it calls. This page walks through it in order, lists every model call by its stage name, and explains three rules that shape the whole run. The pages it links to give each step in detail.

## The shape of a run

```mermaid
flowchart TD
    A["Set up<br/>check input, keys, model, sources"] --> P["WriteProtocolAsync<br/>protocol.md + SHA-256"]
    P --> Q1{{"Queued: AcquireSlotAsync"}}
    Q1 --> S["Screening (holds a slot)<br/>SearchAndScreenAsync,<br/>ChainCitationsAsync, kappa"]
    S --> H{"Human check?"}
    H -- yes --> W["AwaitingScreeningReview<br/>no slot held"]
    H -- no --> Q2
    W --> Q2{{"AcquireSlotAsync"}}
    Q2 --> Y["Synthesizing (holds a slot)<br/>retractions, full texts,<br/>SynthesizeAsync"]
    Y --> D["Complete"]
    D --> F["finally: llm-calls.json,<br/>last ledger save, Unregister"]
```

A run moves through fixed stages, kept in `ReviewStats.ProcessingStage` so the page can show where it is. They are `Queued`, `Screening`, `AwaitingScreeningReview` (only with the human check) and `Synthesizing`, and then one of the endings `Complete`, `Failed`, `Interrupted` or `Cancelled`. The constants are at the top of `PrismaReviewEngine.cs`.

## Step by step

**Setting up.** `ReviewInputGuard.Check` cleans and checks what the reviewer typed; a request that fails it starts nothing. `ResolveKeys` picks the API keys: the visitor's own from `request.UserKeys` when given, otherwise the server's. `LlmFactory.CreateForReview` (or the `ChatFactory` test hook) creates the chat client, and a `RecordingChatCompletionService` wraps it so every model call is recorded ([page 1](01-system-overview.md#the-model-boundary)). `GetSourceAvailability` checks each chosen database. One that was ticked but has no usable key is not searched and is listed in `UnavailableSources`, so the report says it was not searched. All of this goes into a `RunContext`, the in-memory object the rest of the run passes around. The run folder gets its header `run.json` with the stage `Queued`.

**Protocol.** `WriteProtocolAsync` writes `protocol.md`: the question, the research questions (one line each, as "Research question 1 (RQ1)"), the criteria, the sources, the limits and the screening set-up. Its SHA-256 goes into the ledger. This happens before any search, so the protocol's time stamp comes before every result (PRISMA 2020 item 24).

**Queue.** `AcquireSlotAsync` asks the `RunCoordinator` for one of `Runs:MaxConcurrentRuns` slots (3 by default). While it waits, the run shows its place in line. A run holds a slot only for the parts that call the model, so it takes one twice: once for search and screening, once for synthesis. It holds none while a person checks the screening.

**Search and screening** (`Search/PrismaReviewEngine.Search.cs`, `Screening/PrismaReviewEngine.Screening.cs`). The model proposes up to three extra search strings, which are added to the protocol as a dated amendment. Every database is queried with every string, all at once. Each record that comes back is either removed (a duplicate, outside the years, over the per-source cap) or screened, twice with dual screening. With citation chaining on, `ChainCitationsAsync` does the same for the references and citing papers of the included studies. `FinishDualScreeningStats` then works out Cohen's kappa. [Page 3](03-search-and-screening.md) has the details.

**Human check** (optional). With `HumanScreeningReview`, `AwaitScreeningReviewAsync` saves the ledger with the stage `AwaitingScreeningReview` and opens a gate in the coordinator. The page shows `ScreeningReviewPanel.razor`, the reviewer includes or excludes records, and `SubmitScreeningReview` releases the gate with their decisions. If nobody answers within `Runs:ScreeningReviewTimeoutHours` (24), the model's decisions stand and the ledger says so.

**Synthesis** (`Report/PrismaReviewEngine.Report.cs`). `CheckRetractionsAsync` looks up the included studies' DOIs for retractions. `RetrieveFullTextsAsync` fetches legal open-access full texts and splits them into chunks. `SynthesizeAsync` fixes the reference numbers, extracts and appraises each study, builds the grounded context, and calls `GeneratePrismaChecklistReportWithRAGAsync` (`PrismaReviewEngine.ReportDraft.cs`). That method codes the studies into themes, writes one cited subsection per theme, the discussion and the closing sections, and checks and repairs the citations. [Page 4](04-evidence-and-report.md) covers the evidence, [page 12](12-thematic-synthesis.md) the themes, [page 18](18-discussion-and-answers.md) the discussion and answers, and [page 16](16-citation-checks.md) the citation checks.

**Finishing.** Whatever happens, the `finally` block stores the run settings (model, version, temperatures, prompt fingerprint), saves the ledger and `run.json` one last time, writes `llm-calls.json`, and removes the run from the coordinator. A completed run also gets `run-metrics.json` (`WriteRunMetricsAsync`, `RunMetrics.Build`), which is added to the metrics store behind the Metrics page ([page 5](05-ledger-and-archive.md#the-metrics-store)). If a step throws, the `catch` block marks the run `Failed` with a cleaned-up message before throwing again, so the page never shows a run that silently stopped.

### When the model cannot be used

Each step catches its own model failures and carries on, so on its own a run with a dead key would pass every stage and end with an empty report. Two checks prevent that (`Pipeline/PrismaReviewEngine.ModelFailures.cs`). The recorder keeps the first HTTP 401 or 403 as `KeyRefused`, a `ModelKeyRefusedException` with the expiry date when the server gives one, and lets no later call through. The safe points between steps (`Checkpoint`) then end the run `Failed` with a plain message, such as "The model key was refused: it expired on 2026-12-01." After the synthesis, `CheckSomeModelCallWorked` ends a run `Failed` when every model call failed (`AllModelCallsFailedException`). Neither kind of run is added to the metrics store, which also skips older runs whose every call failed (`RunMetricsStore.NoModelCallWorked`). The refused call counts as a model call in `llm-calls.json`, so such a run keeps its free run spent. The start form's key check ([page 1](01-system-overview.md#how-a-click-becomes-a-run)) stops most of them from starting.

## A living review update

A living review (decision 0029) is updated by a new run whose folder already holds the previous version's archive, checked and unpacked into `parent/` (`LivingParent`, [page 5](05-ledger-and-archive.md#a-living-reviews-archive-as-the-next-versions-parent)). `LivingUpdate.RequestFor` builds its request from the previous ledger: the same question, criteria, sources, limits and plan, and the exact search strings that version sent, so the model proposes no new ones; the end year moves up to the current year. The engine reads the previous ledger before anything is searched and stops the run if it cannot (`PrismaReviewEngine.LivingUpdate.cs`). The sources are asked for records from the year the previous version searched, because a relevance ranking would otherwise fill the cap with records already seen; the protocol's own years still decide eligibility. A record that an earlier version screened (same identifier, DOI or normalised title) is removed before screening as "Screened in an earlier version" and does not use the cap. After this update's screening, every earlier screening decision is carried over unchanged with the origin "earlier version", so earlier studies are never chained again, and the earlier included studies join the new ones: their PDFs come from the parent's archive, their full-text source is kept as the earlier version recorded it, and their extraction, whose values already have verified quotes, is reused with its new reference number. The retraction check, the writing and every citation check then run over all included studies. The run's counts (`Stats`) cover only its own records, and `LivingUpdate` in the ledger holds the parent, the version, the year searched from and what was carried over; the protocol gets a "Living review update" section written in code.

The paper says which version it is, all in code (`Report/LivingPaperText.cs`). Its title swaps an ending that names the kind of review, such as ": a pilot systematic search", for ": a living systematic review (version N)", and the label above it reads "AI-generated living systematic review". A strip under the title gives the version, the day it searched, the version it updates and when the next update is due. A section "Changes in this version" opens the paper before the introduction (PRISMA-LSR item L3): how many found records an earlier version had already screened, how many new records were screened, the new studies by reference number, how many studies were carried over, and any carried study removed because Crossref now lists a retraction. Version 1 says it is the first version. An appendix table lists every version with its start date, run id and manifest SHA-256, ending with this one (item L4). The methods open with "Living mode" (`Report/LivingMethodText.cs`): the plan as the protocol states it (item L1) and, in an update, the parts of the method that changed since the previous version (item L2). Each part is compared between the two ledgers: the question, objective, research questions, criteria, sources, search strings, eligible years, the second screener, citation chaining, the screening prompt's version (`ScreeningPrompt` in the ledger, kept for living runs only) and the model. A changed part that decides eligibility is not applied to earlier decisions, which stay as they were made; a changed search part applies to the new search only. A value the previous version did not record is not reported as a change. An appendix table lists every part with both values.

The flow diagram of an update follows the PRISMA 2020 diagram for updated reviews (`PrismaFlowDiagram.cs`). Records an earlier version screened are a removal line of their own, so the boxes still add up; the boxes count only this update's records; and two more boxes give the studies included in earlier versions (less any now found retracted) and the total over all versions. A living run also has the four PRISMA-LSR items as an appendix table and as four extra self-check rows (`PrismaLsrChecklist.cs`, `PaperSelfCheck.PrismaLsr.cs`): L1 to L3 pass when reported or, for a first version, not applicable, and L4, the authors of each version, is left to the authors as a note. The short update note for a search with no new study and the paper page follow in the rest of step L5 of `docs/roadmap/living-review.md`.

## Cancelling

The person who started a run can stop it with `CancelRun(runId, editKey, reason)` in `Pipeline/PrismaReviewEngine.Cancel.cs`, the one entry point for the page and the API. Without the right edit key, or for a run that is finished, unknown or already cancelled, it does nothing and returns false. The coordinator keeps a cancellation token for each live run. A queued run leaves the line at once, and a run waiting for the human check stops waiting. A running one stops at its next safe point: the recorder makes no new model call once the token is cancelled, and `RunReviewAsync` checks the token between steps. A run held by another server instance gets the request through the shared run index.

Every step writes its files whole, and the report page reads only a `Complete` run, so nothing a cancelled run leaves behind is read as finished. The run ends in `Cancelled`, with `CancelledUtc` and `CancelReason` (one line, at most 300 characters, kept as data) in the ledger and in `run.json`, and `RunReviewAsync` throws `RunCancelledException`. After the last safe point the run counts as finished, so a later cancel returns false. The folder stays, with its log and the reason, until the normal clean-up.

The multivocal runner is reached through the same call (`MultivocalRunner.Cancel`, added with `AddCanceller` in `Program.cs`). Each of its steps writes its files and moves the stage on when done, so it stops only between steps. The running step finishes, the status ends `Cancelled`, `run.json` keeps the time and the reason, and starting again continues from the next step. A refused key also stops it between steps: the recorder blocks every call after the first refusal, and the stage goes back to where that step began, since decisions made with refused calls are not the model's. The page shows the same plain message as a systematic run, and a start with a good key runs that step again.

## Every model call, by stage

The stage names below are what `llm-calls.json` records for each call and what the run settings list temperatures for. Screening, extraction and the citation checks run at temperature 0; the writing stages run a little higher.

| Stage | Method | File | What it gives |
|---|---|---|---|
| `search-perspectives` | `GenerateSearchPerspectivesAsync` | `PrismaReviewEngine.SearchStrings.cs` | Up to three extra search strings (protocol amendment) |
| `peer-review-filter` | `IsPeerReviewedAsync` | `PrismaReviewEngine.ScreeningPrompt.cs` | Only with the peer-reviewed-only filter |
| `screening` | `ScreenPaperAsync` (first prompt) | `PrismaReviewEngine.ScreeningPrompt.cs` | Decision, reasoning, summary, confidence |
| `screening-second` | `ScreenPaperAsync` (second prompt) | `PrismaReviewEngine.ScreeningPrompt.cs` | The independent second decision |
| `screening-third` | `ScreenPaperAsync` (first prompt with `ThirdReading.Block`) | `ThirdReading.cs` | Only when the two screenings disagree: the decision that settles it, on the main model |
| `extraction` | `StudyExtractor.ExtractAsync` | `StudyExtractor.cs` | `extraction.json`: data and MMAT answers with quotes |
| `outline` | `ReviewWriter.WriteOutlineAsync` | `ReviewWriter.Themes.cs` | `grounded-outline.txt`: themes, claims, reference numbers |
| `report-draft` | inside `GeneratePrismaChecklistReportWithRAGAsync` | `PrismaReviewEngine.ReportDraft.cs` | Draft PRISMA items as JSON; its front matter is a fallback |
| `thematic-coding` | `ThematicSynthesis.CodeStudiesAsync` | `ThematicSynthesis.cs` | Codes per study, anchored to verified findings |
| `thematic-codebook` | `ThematicSynthesis.BuildCodebookAsync` | `ThematicSynthesis.Codebook.cs` | Themes built from the codes |
| `thematic-coding-second` | `ThematicSynthesis.SecondCodingAsync` | `ThematicSynthesis.Codebook.cs` | Independent theme assignment and kappa (with `Synthesis:DualCoding`) |
| `theme-sections` | `ReviewWriter.WriteThemeAsync` | `ReviewWriter.Themes.cs` | One cited subsection per theme |
| `coverage-fill` | `ReviewWriter.WriteThemeAsync` | `ReviewWriter.Themes.cs` | A revision that adds the theme's uncited studies |
| `theme-repeats` | `ReviewWriter.RevisitRepeatsAsync` | `ReviewWriter.ThemeShape.cs` | A theme's claim that another theme already reports, rewritten to refer to it |
| `discussion` | `ReviewWriter.WriteDiscussionAndAnswersAsync` | `ReviewWriter.Discussion.cs` | The discussion and the answers to the research questions |
| `automated-peer-review` | `ReviewWriter.PeerReviewAsync` (fallback: `PeerReviewAndReviseAsync`) | `ReviewWriter.PeerReview.cs` | Critique and revision; `peer-review-feedback.json` |
| `closing` | `ReviewWriter.WriteClosingAsync` | `ReviewWriter.Closing.cs` | Limitations, implications, future research and the conclusion |
| `artifact` | `ArtifactBuilder.BuildAsync` | `ArtifactBuilder.cs` | The diagram, table or list the reviewer asked for |
| `front-matter` | `ReviewWriter.WriteFrontMatterAsync` | `ReviewWriter.cs` | Title, abstract, rationale and objectives, written last from the checked sections; numbers from code |
| `style` | `LanguageEditor.RefineAcademicProseAsync` | `LanguageEditor.cs` | The language edit of the front matter; `stylistic-transformation-ledger.json`. Its prompt version is pinned in `Golden/prompt-versions.txt` |
| `cited-sections` | `GenerateCitedSectionsAsync` | `PrismaReviewEngine.CitedSections.cs` | Fallback only: synthesis and discussion in one call |
| `citation-check` | `CitationSupportChecker.CheckAsync` | `CitationSupportChecker.cs` | Verdict and quote per citation, with a second check for weak ones; `citation-audit.json`. Also checks the artifact's links (`ArtifactLinks.CheckAsync`) |
| `citation-repair` | `CitationRepairer.RepairAsync`, `SecondPassAsync` | `CitationRepairer.cs`, `CitationRepairer.SecondPass.cs` | Rewrites or drops rejected citations, then checks again; the second pass removes what is still not supported |
| `citation-repair-sense` | `RepairSense.CheckAsync` | `RepairSense.cs` | Whether a repaired paragraph still reads well, and a rewrite when it does not |
| `citation-recheck` | `Grounding.RecheckAsync` | `Grounding.cs` | After the run: one citation checked again when the reviewer asks |

A stage can make more calls than the table suggests. When code rejects a written answer, the stage sends it back once or more, under the same stage name, and the call records how in `RetryForm` (`resend` by default, `edit` with `Llm:RetryAsEdit`, [page 1](01-system-overview.md#the-model-boundary)). The run timeline counts these send-backs per stage, with the reasoning effort each model was sent ([page 5](05-ledger-and-archive.md#the-metrics-store)), so the cost of a send-back can be measured before the edit form is switched on. The multivocal review also uses `extraction-support` and `practitioner-summary`, which a systematic run does not call. Not everything in the report comes from the model. The methods sections (eligibility, sources, search strategy, selection, data collection and appraisal, protocol) are written in code by `MethodsSectionWriter` from the run's own numbers, so they cannot disagree with what happened.

## Why the run is built this way

Three rules run through the whole pipeline. They explain code that might otherwise look over-careful.

First, **the ledger is saved after every step.** `PublishAsync` writes `transparent-process.json` and raises `OnProgressUpdated`. That lets the page follow a run live, lets a reviewer close the tab and come back, and lets a crashed or restarted run be marked honestly.

Second, **results are applied in a fixed order, even when work runs in parallel.** The databases are queried at the same time, and screening handles several records at once (`Llm:FastParallelism`, 16, on the fast model, or `Llm:QualityParallelism`, 8). The results are still applied in source order and record order. So duplicate decisions, reference numbers and the ledger come out the same on every run with the same inputs, whichever request answered first.

Third, **nothing the model says is trusted without a check in code.** Structured answers are validated (`LlmJson`). Extraction and citation quotes must be found in the source text. Reference numbers must exist in the list. The methods text is built from data, a theme's studies come from its codes, and a revision may not drop a citation. Where a check fails, the result is marked, for example "unverifiable", rather than silently dropped. [Page 7](07-extending-and-testing.md) shows how to add a step that keeps these rules.
