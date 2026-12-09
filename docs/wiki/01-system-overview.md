# 1. System overview

TraceableAI is one web application. It shows the pages, runs the reviews in the background and talks to the databases and the language model. It has no database of its own. Every run keeps its files in a folder on disk, and the pages read what they show from that folder. This page names the parts, follows one click to a running review, and explains where state is kept and how every model call is guarded. The [next page](02-review-pipeline.md) follows a review through its steps.

## The parts

The app is a single ASP.NET Core process (`Program.cs`) that serves a Blazor Server interface. The diagram shows what it talks to.

```mermaid
flowchart LR
    B["Browser<br/>/review and /spec-matrix"] <-->|SignalR| UI["Blazor pages<br/>Home.razor, SpecMatrix.razor"]
    B -->|downloads| EP["HTTP endpoints<br/>WorkspaceDownloads.cs"]
    UI --> Q["RunQuotaService"]
    UI -->|starts a run| ENG["PrismaReviewEngine"]
    EP --> ENG
    ENG --> CO["RunCoordinator<br/>slots, queue, gates"]
    ENG --> CA["ReviewCache"]
    ENG --> SRC["Databases<br/>OpenAlex, arXiv, Crossref, ..."]
    ENG --> LLM["Language model<br/>Mistral or OpenAI-compatible"]
    ENG --> WS[("WorkspaceStore/{runId}/")]
    CA --> AD[("App_Data/")]
    Q --> AD
    CL["SessionCleanupWorker"] --> WS
```

In Blazor Server the components run on the server, and only the changes to the page travel to the browser over SignalR. Downloads are the exception. An archive with PDFs in it can be tens of megabytes, too large for a SignalR message, so the report page links to plain HTTP endpoints under `/api/workspace/{id}/`. They are mapped in `Web/WorkspaceDownloads.cs` and serve the archive, `references.bib` and `.ris`, `screened.ris`, `ledger.json`, `protocol.md`, and for multivocal runs `main.tex` and `mlr-report.md`.

| Component | File | Lifetime | What it does |
|---|---|---|---|
| `PrismaReviewEngine` | `PrismaReviewEngine*.cs` | one for the app | Runs systematic reviews, reads and writes run folders, builds the archive |
| `RunCoordinator` | `RunCoordinator.cs` | owned by the engine | Limits how many runs call the model at once, keeps the queue, holds the human-review gates. Every kind of review shares it |
| `RunQuotaService` | `RunQuotaService.cs` | one | Counts runs per visitor and per day, and picks the tier: free, own key or developer |
| `ReviewCache` | `ReviewCache.cs` | one | Reuses search responses for 24 hours and screening decisions for 90 days |
| `SessionCleanupWorker` | `SessionCleanupWorker.cs` | background service | Deletes run folders older than `Runs:RetentionDays` (7) |
| `UiStateContainer` | `UiStateContainer.cs` | one per browser session | Keeps form values and the current run id between pages |
| Sources | `*Source.cs` | one per run and database | Query one database and turn its answer into `AcademicPaper` records |

`Program.cs` builds the engine by hand, because it needs the API keys and several option objects, and then registers it as a singleton. Pages and endpoints therefore share one instance, the `reviewEngine` variable. The multivocal review has its own runner (`MultivocalRunner`) but uses the same run folders (`RunStore`) and the same coordinator, so all reviews wait in one line.

## How a click becomes a run

When the reviewer presses **Start review**, the start form first asks Mistral about any key the reviewer typed (`FormKeyCheck`, the same check the API uses). A refused key starts nothing and costs no run. Then `Home.razor` asks `RunQuotaService.TryReserve` for a place. If one is free, it starts `RunReviewAsync` with `Task.Run` and does not wait for it, because a review takes minutes and the page must stay responsive. The browser moves to `/review/{runId}`. If the reservation succeeded but the run could not start, the page gives it back with `Quota.Refund`.

Progress reaches the page through the engine's `OnProgressUpdated` event. It fires every time the ledger is saved. Every step is written to disk, so a reviewer who closes the tab can come back to `/review/{runId}` and the page rebuilds itself from the files. While the review is written and checked, the ledger is not saved for long stretches. So the engine also keeps live counters for every running run (`LiveStats`, set by `ReportProgress`, dropped when the run ends), and the page shows whichever of the two is further along. When the run is done, the report page `/spec-matrix/{runId}` (`SpecMatrix.razor`) reads the run's files.

A run ends in one of four ways: `Complete`, `Failed` (an error), `Interrupted` (the server restarted) or `Cancelled` (its owner stopped it; see [cancelling](02-review-pipeline.md#cancelling)). When `RunReviewAsync` throws, the page settles the quota with `Quota.GiveBackAfter`. A failed run is given back only when it made no model call, and a cancelled one once per address and tier per UTC day. The folder of every finished run stays until the clean-up removes it.

## Where state lives

There are three kinds of state, and knowing which is which explains most of the design.

The **run folder**, `WorkspaceStore/{runId}/`, is the truth about a review. Its header `run.json` says which module made the run, when it started and how it ended. The ledger `transparent-process.json` is rewritten after every meaningful step, so the folder always shows how far the run got. The pages, the downloads and a restarted server all read from it. [Page 5](05-ledger-and-archive.md) lists its files.

The **memory of a running review** is its `RunContext` (papers, text chunks, duplicate indexes, screening pairs) and the coordinator's slots and gates. It is lost when the process restarts. At start-up `MarkInterruptedRuns` finds ledgers that were still running and marks them `Interrupted`, so nobody waits on a run that will never finish.

The **shared application data** in `App_Data/` holds the cache and the quota counters. It belongs to no single run, and it survives restarts and deploys, which never touch it.

## The model boundary

Every model call passes through two guards: one records it, and one checks its answer.

`RecordingChatCompletionService` (`LlmCallRecorder.cs`) wraps the real client. For each call it records the stage, the model asked for, the temperature, a SHA-256 hash of the prompt and of the response, the tokens, the time taken, and the `reasoning_effort` the call was sent with. The stage is the label set by `LlmStage.Begin("screening")` around the call. That is how `llm-calls.json` lists every call of a run without the pipeline logging anything itself. The recorder also stops a run whose key is refused: it keeps the first HTTP 401 or 403 as `KeyRefused`, and no later call reaches the model.

`LlmFactory` (`Llm/LlmFactory.cs`) builds the client from the `Llm` settings: `Create` for one model, `CreateForReview` for a review. Both providers go through `OpenAICompatibleChatService`. Mistral is called on its own chat completions API, at `https://api.mistral.ai/v1` by default or the EU endpoint through `Llm:MistralBaseUrl` (see [page 8](08-setup-and-configuration.md)). The other provider is any OpenAI-compatible server, such as a local Ollama. Mistral is not called through the Semantic Kernel connector. Reasoning models such as Mistral Large 4 answer with a thinking chunk and then a text chunk, and the connector passed both on, so the JSON reader took the thinking for the answer. `ContentText` reads only the text chunks.

A few request details matter. Mistral calls carry `Llm:ReasoningEffort` (`low` by default); left out, these models reason at `high` and a review is several times slower. `Llm:StageReasoningEffort` can give single stages another effort, so a stage that edits rather than reasons, such as `style`, can think less; the client reads the call's stage label and falls back to `Llm:ReasoningEffort`. A server that rejects an effort is asked again without it, and only that value is left out from then on. Every request sends `top_p` (1 by default), because Mistral refuses temperature 0 with any other value, and every decision runs at temperature 0. When a server refuses a call, the error carries the server's own reason (`ErrorDetail`), so the ledger says why. Each model's calls pass one gate shared by every run on the server (`ModelCallLimiter`).

A systematic review can send its narrow, high-volume checks to a second model. With `Llm:FastModel` set, `StageRoutedChatService` routes each call by its stage label (`LlmStage.Name`). The stages in `LlmOptions.FastStages` (`peer-review-filter`, `screening`, `screening-second`, `citation-check`, `citation-recheck`) go to the fast model at `Llm:FastReasoningEffort` (`none` by default), and the rest stay on `Llm:Model`. With `Llm:SecondScreenerModel` set, `screening-second` goes to that model, so the two screenings do not share one model's blind spots. The router keeps one client per model and sends each call where `LlmOptions.ModelFor(stage)` says. The recorder asks the same question through `IStageModels`, so `llm-calls.json` names the right model even for a failed call. The rest of the code only sees `IChatCompletionService`, which the tests replace with `FakeChatService`.

### Structured answers: LlmJson

Screening decisions, extraction forms, citation verdicts and every other structured answer go through `LlmJson.GetAsync<T>` (`Llm/LlmJson.cs`). It asks for JSON, reads the answer into a typed record and runs a validator written in code. If the answer is unusable, the problem is sent back to the model once, and then the call gives up. A validator that throws on an odd answer counts as a send-back, not a crash. A validator also knows when it checks the last try, so a problem it returns then ends the call.

Before parsing, `LlmJson.ExtractObject` takes the first complete `{...}` object from the reply and makes it readable without guessing. The table shows what it repairs. Valid JSON is never changed.

| In the reply | What `ExtractObject` does |
|---|---|
| Code fences or prose around the object | Ignored; the object ends at its matching brace |
| Real line breaks or tabs inside a text | Written as `\n` and `\t` |
| A backslash that starts no JSON escape | Kept as a literal backslash |
| An unescaped quotation mark inside a text, as in `the "lost in the middle" effect` | Kept as part of the text, since a closing mark is always followed by a comma, colon, bracket or the end |
| Half of a surrogate pair with no partner | Replaced by U+FFFD |
| Braces that never balance (a cut-off answer) | Text up to the last `}`, so the parser's error stays meaningful |

A `null` from the model is a missing value, never an answer (`LlmJson.Nulls.cs`). A null field keeps its default, such as empty text or an empty list. A null entry in a list is dropped. The validator then decides whether what is left will do, exactly as if the model had left the field out.

A send-back has two forms (`LlmJson.Retry.cs`). By default, `resend`, the whole prompt goes out again with "YOUR PREVIOUS ANSWER WAS REJECTED" and the problem at the end, and the model writes its answer again. With `Llm:RetryAsEdit` on, the form is `edit`: a short chat of the original prompt, the rejected JSON as the model's own turn, and a request to fix only the named problem. The first two turns match the first call, so a provider's prompt cache can serve them, and an edit needs less thinking. The validator judges the edit as it judges any answer. An answer that could not be read as JSON has nothing to edit, so it is resent, and a later send-back edits the latest answer. The first call is the same in both forms, so the pinned prompts and the golden `main.tex` do not change. Each send-back in `llm-calls.json` names its form in `RetryForm`; a first call has no such field.

A reply with no JSON object at all is a blank, not a wrong answer (`LlmJson.Blank.cs`, #1357 and #1358). A reasoning model sometimes spends its whole answer on thinking and returns no text; in the 528e935 benchmark runs this lost three of El-Attar's four themes and Kozak's whole closing. A blank does not use one of the call's tries. The first is asked for again with the request just sent, the second with the original prompt and no send-back text, and a third counts as a try, so a model that never answers still fails the call. Each blank is kept in the answer log, and its retry has the form `blank` in `llm-calls.json`. A step can collect every problem sent back inside it (`LlmRejections.Collect`); the theme writer uses this to put each rejected try of a lost theme in its coverage notes.

Text taken from papers is wrapped by `PromptSafety.Wrap` before it goes into a prompt, and scanned by `PromptSafety.Scan` for phrases that read like instructions. [Page 3](03-search-and-screening.md) explains both.
