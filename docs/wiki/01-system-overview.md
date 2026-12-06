# 1. System overview

TraceableAI is a single ASP.NET Core process that serves a Blazor Server user interface and runs literature reviews in the background. There is no database: every run lives in its own folder on disk, and the pages read what they show from those files. This page describes the parts and how they talk to each other; the next page follows one review from start to finish.

## The parts

```mermaid
flowchart LR
    subgraph Browser
        L["Landing page /"]
        D["New review /review"]
        R["Review Output /spec-matrix/{runId}"]
    end

    subgraph App["ASP.NET Core process (Program.cs)"]
        direction TB
        UI["Blazor components<br/>Home.razor, SpecMatrix.razor,<br/>ScreeningReviewPanel.razor"]
        EP["HTTP endpoints<br/>/api/workspace/{id}/archive<br/>/references.bib|ris, /protocol.md"]
        ENG["PrismaReviewEngine<br/>(the pipeline)"]
        COORD["RunCoordinator<br/>run slots, review gate"]
        QUOTA["RunQuotaService<br/>runs per day"]
        CACHE["ReviewCache<br/>search + screening cache"]
        CLEAN["SessionCleanupWorker<br/>deletes old runs"]
    end

    subgraph External["External services"]
        SRC["arXiv, OpenAlex, Semantic Scholar,<br/>Crossref, Scopus, IEEE Xplore"]
        UNP["Unpaywall / publisher PDFs"]
        LLM["Mistral API or any<br/>OpenAI-compatible model"]
    end

    subgraph Disk
        WS["WorkspaceStore/{runId}/<br/>ledger, report, PDFs, raw responses"]
        AD["App_Data/<br/>cache, run-quota.json"]
    end

    D <-->|SignalR| UI
    R <-->|SignalR| UI
    R -->|download links| EP
    UI --> QUOTA
    UI -->|starts a run| ENG
    ENG --> COORD
    ENG --> CACHE
    ENG --> SRC
    ENG --> UNP
    ENG --> LLM
    ENG --> WS
    EP --> ENG
    CACHE --> AD
    QUOTA --> AD
    CLEAN --> WS
```

The browser talks to the app over a SignalR connection, which is how Blazor Server works: the Razor components run on the server, and only the rendered changes travel to the browser. Downloads are the exception. The run archive can be tens of megabytes with PDFs in it, which is too large for a SignalR message, so the Review Output page links to three plain HTTP endpoints in `Program.cs` instead.

## Who owns what

| Component | File | Lifetime | Responsibility |
|---|---|---|---|
| `PrismaReviewEngine` | `PrismaReviewEngine*.cs` | one instance for the app | Runs reviews, reads and writes run folders, builds the archive |
| `RunCoordinator` | `RunCoordinator.cs` | owned by the engine | Limits how many runs call the model at once, keeps the queue, holds the "waiting for human review" gates |
| `RunQuotaService` | `RunQuotaService.cs` | one instance | Counts runs per visitor and per day, decides the tier (free, own key, developer) |
| `ReviewCache` | `ReviewCache.cs` | one instance | Reuses search responses (24 h) and screening decisions (90 days) |
| `SessionCleanupWorker` | `SessionCleanupWorker.cs` | background service | Deletes run folders older than `Runs:RetentionDays` |
| `UiStateContainer` | `UiStateContainer.cs` | one per browser session | Form values and the current run id while the user moves between pages |
| Sources | `*Source.cs` | one per run and source | Query one bibliographic database and turn its response into `AcademicPaper` records |

The engine is created by hand in `Program.cs`, not by the dependency-injection container, because it needs the API keys and several option objects at construction; it is then registered as a singleton so the pages and endpoints all share it. The endpoints use that same instance through the `reviewEngine` variable rather than a handler parameter (see the comment in `Program.cs` for why).

## How a user's click becomes a run

```mermaid
sequenceDiagram
    actor U as User
    participant H as Home.razor
    participant Q as RunQuotaService
    participant E as PrismaReviewEngine
    participant C as RunCoordinator
    participant F as WorkspaceStore/{runId}

    U->>H: Start review
    H->>Q: TryReserve(client, tier)
    Q-->>H: allowed + lease
    H->>E: Task.Run(RunReviewAsync(runId, request))
    H-->>U: navigates to /review/{runId}
    E->>F: protocol.md, transparent-process.json
    E->>C: AcquireSlotAsync (waits in queue if full)
    loop every stage
        E->>F: save ledger
        E-->>H: OnProgressUpdated(runId, stats)
        H-->>U: funnel and status update
    end
    E->>F: prisma-report.json, audit files
    U->>H: open Review Output
    H->>F: SpecMatrix.razor reads the files
```

`Home.razor` starts the run with `Task.Run` and does not wait for it: a review takes minutes, and the page must stay responsive. Progress reaches the page through the engine's `OnProgressUpdated` event, which fires every time the ledger is saved. Because every step is also written to disk, a user who closes the tab can come back to `/review/{runId}` and the page rebuilds itself from the files. The ledger is not saved while the review is written and checked, so a page opened then would show the last saved step until the next event, which can be minutes away during one long model call. The engine therefore keeps the live counters of every running run (`LiveStats`, set by `ReportProgress` and forgotten when the run ends), and the page takes whichever of the two is further along. If the quota reservation succeeded but the run could not start, the page gives the reservation back with `Quota.Refund(lease)`.

A run can end in four ways: `Complete`, `Failed` (an error), `Interrupted` (the server restarted) or `Cancelled` (its owner stopped it with `CancelRun`; see [page 2](02-review-pipeline.md)). When `RunReviewAsync` ends with an exception, the page settles the quota with `Quota.GiveBackAfter(lease, exception)`: a failed run is given back only when it made no model call (the count in its ledger), and a cancelled one once per address and tier per UTC day. Before any of that, the start form asks Mistral about a key the reviewer typed (`FormKeyCheck`, the same check as the API's, #856 and #983), and a refused key starts no run and uses none of the reviewer's runs. The folder of every finished run stays until the clean-up removes it.

## Where state lives

There are three kinds of state, and knowing which is which explains most of the design.

The **run folder** (`WorkspaceStore/{runId}/`) is the source of truth for a review. The ledger `transparent-process.json` is rewritten after every meaningful step, so the folder always reflects how far the run got. The pages, the download endpoints and a restarted server all read from it. Its contents are described on [page 5](05-ledger-and-archive.md).

The **in-memory state** of a running review is the `RunContext` inside the engine (papers, text chunks, duplicate indexes, dual-screening pairs) and the `RunCoordinator`'s slots and gates. It is lost when the process restarts. On start-up, `MarkInterruptedRuns` finds ledgers that were still running and marks them "Interrupted", so the user sees an honest status instead of a run that seems to hang forever.

The **shared application data** in `App_Data/` is the cache and the quota counters. It survives restarts and deploys (the deploy job never touches it) and is not tied to any single run.

## The model boundary

Every call to the language model goes through `RecordingChatCompletionService` (`LlmCallRecorder.cs`), which wraps the real client and records the stage, model, temperature, a SHA-256 hash of the prompt and the response, token usage and timing. The stage name comes from `LlmStage.Begin("screening")` blocks around each call. That is how `llm-calls.json` can list every call of a run without the pipeline code having to log anything itself.

Which model is used is decided by `LlmFactory.Create` (`LlmProvider.cs`) from the `Llm` configuration section. Both providers go through `OpenAICompatibleChatService`: Mistral on its own chat completions API (`https://api.mistral.ai/v1` by default, or the EU endpoint through `Llm:MistralBaseUrl`, see page 8), or any OpenAI-compatible endpoint, including a local Ollama server. Mistral is not called through the Semantic Kernel connector, because reasoning models such as Mistral Large 4 answer with a list of chunks, a thinking chunk followed by a text chunk. The connector passed the whole list on, and the JSON reader took the thinking chunk for the answer, so every structured answer failed validation. `ContentText` now reads only the text chunks, so the model's reasoning never reaches the rest of the code. Mistral calls also carry `Llm:ReasoningEffort` (`low` by default), since these models otherwise reason at `high` and a review becomes several times slower. A systematic review can use a second model for its narrow checks: with `Llm:FastModel` set, `LlmFactory.CreateForReview` wraps both clients in `StageRoutedChatService`, which sends each call by its stage label (`LlmStage.Name`). The peer-review filter, `screening`, `screening-second`, `citation-check` and `citation-recheck` go to the fast model, at `Llm:FastReasoningEffort`, and all other stages go to `Llm:Model`. With `Llm:SecondScreenerModel` set, `screening-second` goes to that model instead, through a client of its own or the main model's when it is the main model (#777); the router keeps one client per model and sends a stage to the client of `LlmOptions.ModelFor(stage)`. The routing needs nothing from the prompt code, and the recorder asks the router which model a stage goes to (`IStageModels`), so `llm-calls.json` has the right `ModelRequested` even for a failed call. Every request sends `top_p` from its settings (1 by default), as the connector did: Mistral refuses temperature 0, which every decision uses, with any other `top_p` ("top_p must be 1 when using greedy sampling"). When a server refuses a call, the error names the server's own reason (`ErrorDetail`), so the ledger and the log say why a record could not be screened. Each entry in `llm-calls.json` also records the `reasoning_effort` the call was sent with (empty when none was sent), so a slow run shows whether the model reasoned at the requested effort. The rest of the code only sees `IChatCompletionService`, which is also what the tests replace with `FakeChatService`.

Structured answers (screening decisions, extraction forms, citation verdicts) go through `LlmJson.GetAsync<T>`, which asks for JSON, validates the answer with a check function and, if the answer is unusable, sends the problem back to the model once before giving up. Before parsing, `LlmJson.ExtractObject` takes the first complete object from the reply and turns real line breaks inside quoted text into `\n`; models often write long prose fields that way, which plain JSON does not allow. A quotation mark inside a text that the model did not escape, as in `the "lost in the middle" effect`, is kept as part of the text: in valid JSON a closing quotation mark is always followed by a comma, a colon, a bracket or the end, so any other is part of the text, and valid JSON is never changed. A `null` from the model is read as a missing value, never as an answer: a null field keeps its default (empty text, an empty list), a null entry in a list is dropped, and the validator in code then decides whether what is left is acceptable, exactly as when the model leaves a field out. A validator that fails on an unexpected answer is a send-back too, not a crash (`LlmJson.Nulls.cs`). A send-back has two forms (`LlmJson.Retry.cs`, #1037). By default the whole prompt goes out again with "YOUR PREVIOUS ANSWER WAS REJECTED" and the problem at the end, so the model writes its answer again from nothing. With `Llm:RetryAsEdit` on, the send-back is a short chat instead: the original prompt, the rejected JSON as the model's own answer, and a request to return the same JSON with only the named problem fixed. The first two turns are the same as the first call, so a provider's prompt cache can serve them, and an edit needs less thinking than a fresh write. The validator judges the edited answer exactly as before. When the answer could not be read as JSON there is nothing to edit, so the old form is used. A later send-back edits the latest answer, not the first. The first call is the same in both forms, so the pinned prompts and the golden `main.tex` do not change. Each entry in `llm-calls.json` names the form of its send-back in `RetryForm` (`resend` or `edit`); a first call has no such field. Text taken from papers is always wrapped by `PromptSafety.Wrap` before it goes into a prompt, and scanned by `PromptSafety.Scan` for instruction-like phrases; see [page 3](03-search-and-screening.md).
