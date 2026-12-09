# 5. Ledger, archive and data model

A review is only as trustworthy as its record. TraceableAI saves every decision a run makes in files on the server, and anyone can download them as one archive with a fingerprint for each file. This page lists those files, the types they hold, how the archive and `main.tex` are built from them, and what each public copy of a run may share.

## The run folder

Every run has a folder `WorkspaceStore/{runId}/`, where the run id is a GUID written as 32 hex digits. Only `RunStore.FolderOf` builds the path, and it refuses any path outside the workspace. `RunStore` (in `Runs/`) serves every kind of review: it reads the header, checks edit keys, keeps notes and deletes runs.

The central file is the **ledger**, `transparent-process.json`, which holds the whole `ReviewState` of a systematic run. The other files keep one step's decisions in more detail. A multivocal run keeps other files, described on [page 19](19-multivocal-run-folder.md).

| File | Written by | When | What it holds |
|---|---|---|---|
| `run.json` | `RunHeader.WriteAsync` | At the start; again when the run ends, is marked interrupted or is cancelled | The **header**: run id, module, card, start time, final stage, end time, and for a cancelled run `CancelledUtc` and `CancelReason`. A folder without one is an older systematic run |
| `owner.json` | the dashboard | At the start | The SHA-256 of the run's edit key. Never in the archive |
| `protocol.md` | `WriteProtocolAsync`, `ProtocolWriter` | Before the search; a dated amendment once the search strings are known | Question, research questions, criteria, sources, limits, screening set-up |
| `transparent-process.json` | `SaveStateAsync`, through `PublishAsync` | After every step | The ledger |
| `SourceResponses/*.json`, `*.xml` | `SaveRawResponses` | Search and citation chaining | Each source's answer exactly as received |
| `retraction-check.json` | `CheckRetractionsAsync` | Before the full texts are read | Each lookup with its saved answer and SHA-256, each notice (type, DOI, source, date), and the outcome; the ledger keeps it as `RetractionCheck` ([page 4](04-evidence-and-report.md#retraction-check)) |
| `*.pdf` | `FullTextDownloader` | Synthesis | The open-access full texts the run used |
| `extraction.json` | `ExtractStudiesAsync` | Synthesis | Extracted data and MMAT answers, each with its quote |
| `reference-enrichment.json` | `EnrichReferencesAsync` | Before the references are numbered | Each lookup (service, address without e-mail or key, status, saved answer and its SHA-256), the fields filled and from where, answers not used and why, the reference before and after, and `Completed` when a field was filled ([page 4](04-evidence-and-report.md#reference-enrichment)) |
| `reference-reality.json` | `CheckReferenceRealityAsync` | Right after the enrichment | Each reference's lookups (service, address, status, saved answer and its SHA-256), how it was found (DOI, arXiv number or title), the fields compared, each difference with the reference's and the record's value, and the verdict ([page 16](16-citation-checks.md#reference-check)) |
| `thematic-codebook.json` | report generation | Synthesis | Codes with their anchors (`FromCache` on a reused code), themes, second coding and kappa, coverage per theme, studies not cited and why, and `Reuse` (coding answers reused, and whether the codebook was) |
| `grounded-outline.txt` | report generation | Synthesis | Themes, claims and the reference numbers behind them |
| `peer-review-feedback.json` | report generation | Synthesis | Reviewer comments, text before and after revision, and each section revision with whether the guard kept it |
| `stylistic-transformation-ledger.json` | report generation | Synthesis | Each language edit before and after, its prompt version, plain-English measurements before and after (`Before`, `After`), and the flags of the text kept |
| `citation-audit.json` | report generation | Synthesis | Removed markers; verdict and quote per cited sentence and artifact element; each repair before and after with its pass; citations the second pass removed; the sense check of repaired paragraphs (`SenseChecks`); the summary before and after repair; studies not cited; Markdown removed from the prose |
| `prisma-report.json` | report generation | At the end | The PRISMA items on the Review Output page |
| `llm-calls.json` | the `finally` block of `RunReviewAsync` | At the end | Every model call and the run's settings |
| `llm-answers.json.gz` | the `finally` block of `RunReviewAsync`, with `llm-calls.json` | At the end, when it holds an answer | The text of the answers the code rejected, with the problem; in a developer-token run every answer, by its prompt's SHA-256 (as below) |
| `run-timeline.json` | the `finally` block of `RunReviewAsync`, with `llm-calls.json` | At the end | Where the run's time went, worked out from the call log (`RunTimeline`), as below |
| `run-metrics.json` | `WriteRunMetricsAsync` | End of a completed run | Quality and cost figures, also added to the metrics store |
| `progress-step.json` | `RunStepFile.Save`, from `ReportProgress` | Whenever the run page's step changes | The step, how far it is, its detail line, and `Memory` |
| `reviewer-notes.json` | the Review Output page | When the reviewer saves a note | Notes on citations and included studies (`ReviewerNote`), never sent to the model |
| `report-edits.json` | `EditReportSentenceAsync`, `UndoReportEditAsync` | When the reviewer edits or undoes a sentence of the report | Every edit in order (`ReportEditLog`), as below |

`report-edits.json` records each edit's field and sentence number, the text before and after, who made it (the edit key's owner) and when, a verdict with its quote for each citation in the new text, the model and the app version. An undo is one more entry. The run's own files never change: the report page, main.tex and the API put the edits in place when they read the report ([page 16](16-citation-checks.md)).

### Saving safely, and knowing where a run stopped

The ledger is written with `SafeFile.WriteAllTextAsync`: a temporary copy is moved into place, so a reader never sees half a file. On Windows the move can fail for a moment ("Access to the path is denied") while an antivirus scanner or the search indexer holds the old file, which would stop a run that saves many times a second, such as screening served from the cache. So the move is retried a few times, then the file is overwritten in place, and the run stops only if that fails too.

The ledger is saved at a few points only, but `progress-step.json` is written at once whenever the step changes. After a restart, `MarkInterrupted` reads it back into the ledger when the ledger is behind, so the message names the step: "It stopped at the Writing step." The ledger's `MemoryReadings` holds one `MemoryReading` per step: the step, the time, and the process's working set, managed heap after the last collection and peak working set, in MB, read as the step begins with no collection forced. Two more readings mark waits that call no model, so the run's timeline can name them (#1331): `queued` when the run waits for a slot, before the search or before the evidence, and `retractions` when the retraction check begins. `progress-step.json` holds the same reading, and the restart check copies the last one into the ledger of a run it marks interrupted. A run that died with the server thus shows how much memory the process held when its last step began. The figures cover the whole process, which serves every run.

### Files built on download

`main.tex`, `references.bib`, `references.ris`, `screened.ris`, `certainty.json` (the certainty of each answer, when the run has research questions) and `manifest.json` are never stored. They are built from the files above when the archive is downloaded. A run that was interrupted, failed or cancelled still gets a main.tex, which opens with a boxed notice written in code (`PrismaReviewEngine.UnfinishedNotice`): the review did not finish, the step where it stopped, and that its "Pending" parts were never written. So the archive, its manifest and the main.tex address behave the same for every run.

## The metrics store

`App_Data/metrics/runs.jsonl` (`RunMetricsStore`) keeps one line of `RunMetrics` per completed run, outside the run folders. The clean-up never removes it, so quality can be compared across months and app versions. It holds no research question (only its hash) and no paper text. The lines download as CSV and JSON; `docs/metrics-dictionary.md` describes every column.

`ConfigFingerprint` hashes the model, the app version and the settings that shape the output, so runs with the same fingerprint were made the same way. The prompt fingerprint in `llm-calls.json` cannot do this: it hashes the prompts with their paper excerpts, so it differs between any two reviews.

`RunMetrics.AddCost` counts a run's effort from its `llm-calls.json`, for both kinds of review: calls, retries (attempts after the first), failed calls, summed call time, tokens in (`InputTokens`, of which `CachedInputTokens` came from the provider's cache) and out (`OutputTokens`, of which `ReasoningTokens` went on reasoning). Each is given in total, by stage (`CostByStage`) and by model (`CostByModel`). `LlmMinutes` sums every call's time, so it can exceed `DurationMinutes` when calls run side by side. Usage is stored as JSON text, and Mistral's is a JSON string inside that, so `LlmUsage.Parse` unwraps up to three levels and reads the Mistral, OpenAI and .NET names. Older lines whose usage could not be read keep `Tokens` at 0 and lack the cost fields, which read as unknown, not 0.

`llm-calls.json` keeps only fingerprints of each prompt and answer. To debug a fault or replay a run, `llm-answers.json.gz` keeps a slice of the answers' text ([#627](https://github.com/lauPhilip/au-btech-literature-review-agent/issues/627), [decision 0022](../decisions/0022-slim-answer-store.md)). Every run keeps each answer that `LlmJson` rejected, with the problem it sent back, so a section lost to an answer that was not JSON can be read afterwards. A developer-token run, which is how the benchmarks run, keeps every answer as well, keyed by its prompt's SHA-256, so it can be replayed without the model. Prompts are never kept: they are built again in code from inputs the archive holds, and they are seven times the size of the answers. On the Razaq benchmark run, a full store would add about 1.2 MB zipped, every answer about 180 KB, and the rejected answers about 10 KB. An answer is linked to its line in `llm-calls.json` by `ResponseSha256`, a rejected answer over 20,000 characters is cut and marked `Cut`, and the file is gzipped JSON (`Kept` is `rejected` or `all`). The multivocal review writes it too, after each step, and each start of a run adds its answers after those of earlier starts ([#1367](https://github.com/lauPhilip/au-btech-literature-review-agent/issues/1367)). A multivocal run has no developer token, so it keeps every answer when the server runs in Development, which is where multivocal runs are made for replay, and only the rejected ones elsewhere.

Each call in `llm-calls.json` has `StartedUtc` and, since #1035, `EndedUtc`: when it returned or failed, retries included, to the millisecond, on the same clock as `DurationMs`. `RunTimeline.Build` turns the two into the run's timeline, which is written to `run-timeline.json` and kept in `run-metrics.json` as `Timeline`. Per stage it gives the first start, the last end, the wall time between them, the busy time (when at least one of the stage's calls ran), the summed call time, the most calls that ran at once, its send-backs (calls with a `RetryForm`, which sent a rejected answer back, [#1037](https://github.com/lauPhilip/au-btech-literature-review-agent/issues/1037)) and the reasoning effort each model was sent (`Efforts`, such as "mistral-large: low", or "none" when no effort was sent). For the run it gives the span from the first call to the last, the time a call was running, and the rest, when no call ran: search, full-text downloads and enrichment. The critical path is the chain of calls that set the run's length. It starts at the call that ended last and steps back, each time, to the call that ended latest before the current one started; calls of one stage in a row form one step, with the wait before them. A log written before `EndedUtc` gives an empty timeline, so older runs have no file and no `Timeline`. The multivocal run writes the file from its whole log, so a run started again shows the pause. To read it from an archive or run folder, `tools/Benchmark/timeline.py` prints the stages and the critical path as tables and adds each gap of 30 seconds or more when no model call ran, with the stages before and after it and the run's steps that ran in it (from the ledger's `MemoryReadings`) ([its guide](../../tools/Benchmark/README.md#where-a-runs-time-went)).

`ReviewType` is `systematic` or `multivocal` (an older line is read from its settings). `ScreeningKappaBasis` says what the screening kappa covers: `all records` in a systematic run; `audit sample` in a multivocal run screened from 23 November 2026 (each pool's seeded random sample, with the targeted second screenings counted apart, as agreed out of screened again); or `all sources` in an older multivocal run, which has no `AuditSeed`. A multivocal line also has `GreyPool` and, with academic databases, `FormalPool` (`RunMetrics.Pools.cs`). `MultivocalRunLog.Pool` fills them from the counts behind the run view and the flow diagram (`MultivocalPools.For`): found, removed before screening, screened, included, excluded, kappa and its basis, screened twice, the audit sample, the targeted second screenings and how many agreed, kept, below the threshold, not assessed, extracted, and read on the abstract alone; the grey pool adds its Table 7 sources and their mean points, the formal pool its MMAT appraisals and how many were empirical. `MeanQualityPoints` is the grey pool's mean only.

## The run folder of a multivocal run

A multivocal or grey literature review keeps one file per step in the same kind of folder, and `MultivocalModule.ArchiveFiles` lists those that go into the archive. [Page 19](19-multivocal-run-folder.md) describes each file, the rules that clean tool names, the written paper, the references of grey sources and the page snapshots.

## The data model

The ledger of a systematic run is one `ReviewState`, made from the request that started it.

```mermaid
classDiagram
    class ReviewRequest {
        Query, Objective, ResearchQuestions
        Inclusion, Exclusion
        MaxResultsPerSource, YearFrom, YearTo
        SelectedSources, UserKeys
        DualScreening, CitationChaining
        HumanScreeningReview, PeerReviewOnly
    }
    class ReviewState {
        ReviewId, Timestamp, SearchQuery
        ProtocolSha256, ProtocolHash
        SearchPerspectives, SelectedSources
        UnavailableSources, FullTextSources
        RunSettings, FailureMessage, CompletedUtc
    }
    class ReviewStats {
        ProcessingStage, QueuePosition
        TotalIdentified, DuplicatesRemoved
        OutsideDateRange, CappedBeyondMaxResults
        Screened, Included, Excluded
        DualScreened, ScreeningDisagreements, ScreeningKappa
        UncertainDecisions, InjectionSuspected
        FullTextRetrieved, CitationsChecked ...
        ThemesIdentified, StudiesCoded
        StudiesCitedInSynthesis, CodingKappa
        CitationsRepaired, CitationsRemoved, CitationsOutsideTheme
    }
    class ThematicCodebook {
        Codes, Themes, Uncoded
        Coverage, SecondCoding, NotCited
        FallbackReason
    }
    class PlatformSearchLog {
        SourceName, QueryUsed, Timestamp
        Status, PapersFound, ErrorMessage
        RawResponseFile, RawResponseSha256, FromCache
    }
    class RemovedRecord {
        PaperId, Title, Source, Reason, DuplicateOf
    }
    class ScreeningLog {
        PaperId, Title, Decision, Reasoning
        SecondDecision, SecondReasoning
        RecordSubject, OnSubject
        SecondRecordSubject, SecondOnSubject
        Confidence, Uncertain, InjectionFlags
        Origin, FromCache, HumanReviewed
        ApaCitation, VenueType, Year, Doi, Abstract
    }
    class IncludedPaperMetricRow {
        ReferenceNumber, Title, ApaCitation
        VenueType, Year, Quartile, Category
    }
    class StudyExtraction {
        ReferenceNumber, EvidenceBasis, StudyType
        Method, Sample, KeyFindings, Limitations
        AppraisalCategory, Appraisal
    }
    class PrismaReport {
        TitleItem, AbstractItem, RationaleItem
        EligibilityItem, SourcesItem, SelectionProcessItem
        SynthesisResultsItem, DiscussionItem
        EvidenceLimitationsItem, ReviewLimitationsItem
        ImplicationsItem, FutureResearchItem, ConclusionItem
        ResearchAnswers
        CitationCheckSummary, ProtocolItem ...
    }
    ReviewRequest ..> ReviewState : RunReviewAsync creates
    ReviewState "1" *-- "1" ReviewStats : Stats
    ReviewState "1" *-- "*" PlatformSearchLog : SearchLogs
    ReviewState "1" *-- "*" RemovedRecord : RemovedBeforeScreening
    ReviewState "1" *-- "*" ScreeningLog : Phases.Screening
    ReviewState "1" *-- "*" IncludedPaperMetricRow : SynthesizedRecords
    ReviewState "1" *-- "*" StudyExtraction : Extractions
    ReviewState "1" *-- "0..1" ThematicCodebook : ThematicSynthesis
    ReviewState ..> PrismaReport : written alongside
```

`ReviewState`, `ReviewStats` and `ReviewPhases` are in `ReviewState.cs`; `PrismaReport`, its sections and the peer-review log in `PrismaReport.cs`; the records, the request and `AcademicPaper` in `ReviewModels.cs`; `StudyExtraction` in `StudyExtraction.cs`; `CitationSupportResult` in `CitationSupportResult.cs`; and `RunSettingsRecord` and `LlmCallRecord` in `LlmCallRecorder.cs`. `AcademicPaper` is the shape every source returns: id, title, abstract, date, authors, venue, DOI, URL and PDF link.

Three rules keep the ledger readable years later. Records are **added, never removed**: a duplicate becomes a `RemovedRecord` with a reason, a failed screening a `ScreeningLog` with the decision "Error". The counts in `ReviewStats` **come from the same events** as the lists, so `PrismaFlowCounts.From(state).IsConsistent` can check that the PRISMA flow adds up. And the ledger is **JSON with the classes' property names**, so renaming a property breaks older runs: add a new one instead.

## The downloadable archive

```mermaid
flowchart LR
    DL["GET /api/workspace/{id}/archive"] --> B["BuildGeneratedFiles<br/>from the ledger and prisma-report.json"]
    B --> T["main.tex, references.bib, .ris"]
    F["Run folder files,<br/>SourcePapers/, SourceResponses/"] --> W["RunArchive.Write<br/>copies and fingerprints each file"]
    T --> W
    W --> M["manifest.json<br/>SHA-256 of every file"]
    M --> Z["zip, kept in the run folder"]
```

`GenerateWorkspaceArchiveFromDisk` loads the ledger and `prisma-report.json`. `BuildGeneratedFiles` fills the shared paper shape (`Report/ReviewPaper.cs`) with the report, method items, figures and tables, has `PaperLatex.Build` write `main.tex`, and writes the bibliographies with `BibliographyExporter`. `WriteWorkspaceArchive` (`Report/PrismaReviewEngine.ArchiveWrite.cs`) passes them to `RunArchive.Write` (`Report/RunArchive.cs`), which every kind of review shares.

`RunArchive.Write` adds the run folder's files in the order of the module's `ArchiveFiles`, then any of `RunArchive.CoreFiles` the module did not list, then the source texts and answers. A downloaded PDF is named by its paper's key (`fulltext-….pdf`), with a JSON record beside it naming the paper. Last comes `manifest.json`: the SHA-256 of each file, the tool and model version, and its own fingerprint. Each file is copied from disk in 80 KB pieces and fingerprinted as it goes, so the manifest holds the hash of exactly the bytes written, and the zip is written to a file in the run folder (`RunArchiveCache`), not to memory. Files open with `FileShare.ReadWrite`, so a download never fails because the run is writing its ledger. `RunArchiveStreamTests` checks that the zip unpacks to exactly what a builder holding every file in memory makes (the zips cannot match byte for byte, as a zip stores when each entry was written). `ExportReferences` serves the BibTeX and RIS files alone for the "BibTeX" and "RIS" links, and `MainTexFromDisk` builds `main.tex` alone, without the source texts, for the API and MCP server's `get_review_file main.tex`.

`RunManifest.Verify` recomputes the fingerprints, and the tests use it to prove an archive unchanged. `RunManifest.CheckArchive` checks a whole zip for the `/verify` page: it lists changed, missing and added files apart and checks the manifest's own fingerprint (`ManifestIsIntact`). It also compares every raw answer in `SourceResponses/` with the SHA-256 that the ledger (`transparent-process.json`, `SearchLogs`) recorded for it and lists those that differ (`RawAnswersChanged`), even when the manifest matches the file, because a file overwritten during the run would otherwise pass (issue #1176). Anyone can upload, so it stops at 5,000 files or 400 MB unpacked, counted while unpacking rather than trusted from the zip's directory, and it fingerprints each file as it unpacks it, keeping only `manifest.json`, so it holds one buffer of one file at a time.

To check an unpacked archive by hand, compare a file's fingerprint with `manifest.json`: `Get-FileHash -Algorithm SHA256 main.tex` on Windows, `sha256sum main.tex` on macOS and Linux. The manifest also records the app version with its Git commit, the model and the protocol fingerprint, and marks the archive as AI-generated with `"AiGenerated": true` and a `Generator` block naming the tool and its models ([page 11](11-compliance.md)).

### A living review's archive as the next version's parent

A living review (decision 0029) keeps no run folder between updates, so its archive carries it. When a living run's archive is written, `RunArchive.Write` returns the SHA-256 that its manifest gives itself, and `LivingVersionStore` lists it in `App_Data/living/<run id>/`, one empty file per archive; nothing else is kept. Every download is listed, since notes or edits may change the manifest. An update accepts a parent only through `LivingParent.Check`: every file matches the manifest and the manifest matches itself, as on `/verify`; the manifest's hash is on this site's list, because a manifest is hashed but not signed, so an edited archive with recomputed hashes would otherwise pass; `run.json` names the systematic module and the living card; the ledger is a living review's with its plan; and `living-chain.json`, when present, is well formed. A refused archive gets one plain reason per fault, before any model call. `LivingParent.SeedAsync` unpacks an accepted archive into the update's `parent/` folder, skipping any entry whose path would leave it, and writes the update's `living-chain.json`: every earlier version, oldest first, with its run id, version, start time and manifest SHA-256. The file is in the systematic module's archive list, so each version carries the chain that leads to it.

## Two archives and the gallery copy: what each may share

A run can leave the server in three forms, and copyright decides what each may hold. The **owner's run archive** (`/api/workspace/{id}/archive`, `Report/RunArchive.cs`) is for the person who ran the review and holds everything. The **archive to share** (`/api/workspace/{id}/deposit`, `Report/DepositArchive.cs`) is for a public repository such as Zenodo or OSF; the report's data availability statement points to it. The **gallery copy** (`Runs/GallerySnapshot.cs`) is the report anyone can read at `/gallery/{id}`. The public forms exist because publishers' terms do not stretch to a public platform: the Scopus API terms forbid showing Scopus data on a public website, and the STM permission guidelines, which allow up to 400 words from a work, cover publications, not platforms.

| Content | Owner's archive | Archive to share | Gallery copy |
|---|---|---|---|
| Ledger, report, extraction, codebook, citation audit, protocol, `main.tex`, references | yes | yes, in public form | the report files only, in public form |
| Abstracts of screened records | all | arXiv's only | arXiv's only |
| Quotes from sources | whole | at most 50 words each, 300 per source | at most 50 words each, 300 per source |
| Downloaded papers (`SourcePapers/`) | all | only with a CC or public-domain licence on file | none |
| Raw answers (`SourceResponses/`) | all | OpenAlex, arXiv, Crossref and Unpaywall only | none |
| `llm-calls.json` (its prompts hold the papers' text) | yes | no | no |
| `llm-answers.json.gz` (it quotes the papers' text) | yes | no | no |
| What was changed | | `deposit.json`, `DEPOSIT-README.md` | `public-copy.json` |

`Report/PublicCopy.cs` writes the public form, walking every JSON file in name order. It empties every `Abstract` unless the record is arXiv's, by its id or its `10.48550/arXiv.` DOI, as arXiv gives its metadata under CC0; an OpenAlex or Semantic Scholar abstract is the publisher's text and goes too. Every `Quote` and `SecondQuote` belongs to the source named by the nearest `ReferenceNumber` or `Reference`, else its `PaperId`. A quote keeps at most 50 words, and a source at most 300 across the copy; the same quote in two files (the extraction is in `extraction.json` and the ledger) is cut the same way and counted once. A shortened quote ends with "…" and "[shortened in this public copy; the full quote is in the owner's run archive]", so every page that shows it, the printed gallery report included, says where it was cut. The record lists each shortened quote with its file, JSON path, source, words before and after, and the SHA-256 of the full quote, which finds and checks it in the owner's archive. A file that is not valid JSON is left out, as it cannot be checked.

The archive to share is made from the owner's zip, so it works for every kind of review. A downloaded paper stays only when a saved answer gives it an open licence (`Report/DepositLicences.cs`): an OpenAlex work or Unpaywall record whose best, primary or any open location has a Creative Commons or public-domain licence, matched to the PDF by title, or by the DOI or OpenAlex id of the ledger record whose title named the PDF (`FullTextDownloader.PdfFileName`). The Unpaywall answer a PDF came through is kept for this in `SourceResponses/unpaywall-<sha>.json`. Nothing is looked up again, so the copy is the same each time. A raw answer stays only when its file name names an open service and no licensed database; Scopus and ScienceDirect, IEEE Xplore, Semantic Scholar, grey sources and any folder the rules do not know are left out. `deposit.json` lists every file left out, with the reason and its SHA-256 in the owner's manifest, and every file changed, with both fingerprints. The copy has its own `manifest.json`, so `/verify` checks it like any archive. It is written to a `.tmp` file in the run folder and deleted when the download ends.

## How main.tex is built

`BuildGeneratedFiles` writes `main.tex` line by line. [Page 15](15-paper-and-latex.md) covers the page layout, the shared escape, the check of model-written diagrams and the golden files; this section covers the characters, the file's shape and what the systematic paper holds.

### Characters and a readable file

Text from the model or from sources passes through `EscapeLatexText` (`PaperLatex.Escape`), which escapes LaTeX's special characters and removes trailing spaces only, so every paragraph keeps its full stop. Reference lines go through `PaperLatex.EscapeReference`, which also drops a trailing full stop, comma or slash, as a bibitem ends without one. "10^6" or "10^-3" in a quoted finding is set as a power (`$10^{6}$`); any other caret stays text. The preamble reads UTF-8 and sets text in T1, the encoding the TeX Gyre fonts are made for. pdflatex stops at any character it cannot set, so `LatexText.Map` passes only characters the preamble sets (found by compiling the Latin, punctuation, arrow and maths blocks with the stricter OT1 preamble). It writes Greek letters and common maths symbols as LaTeX (`$\alpha$`, `$\approx$`), gives a letter with an accent the fonts lack its base letter ("ą" becomes "a", "Þ" "Th"), makes guillemets and low quotes LaTeX quotes, drops emoji and zero-width characters, and writes "?" for anything else, such as Chinese or Cyrillic.

Researchers open main.tex in Overleaf or pass it on, so it is written to be read. `PaperLatex.cs` writes the body, `PaperLatex.Preamble.cs` the header comment and preamble, and `PaperLatex.Escape.cs` every escaper. The file opens with a comment on what it is, what code and what the model wrote, and how to compile it. The preamble is grouped under `%%` headings (encoding and fonts, page layout, maths, tables, figures, citations and links), with hyperref last, carrying the title, the print front page's author line ("TraceableAI – artificial researcher"), the kind of review and the keywords derived in code (`ArticleInfo`). The body has blank lines between blocks and one sentence per line (`PaperLatex.Prose`), which LaTeX reads as spaces. Every section has a `\label`, every figure and table a `\caption` and `\label`, and the text points at them with `\ref` (Table~\ref{tab:A.1}). Tables use booktabs rules and ragged-right columns. A citation is a `\cite` whose key matches the work in references.bib (`PaperLatex.BibKeys`), and the cite package sorts and ranges the numbers. The reference list stays a `thebibliography` in APA 7 written in code, because the references are built and completed in code (`ApaCitationBuilder`, the enrichment) and no BibTeX style gives the same text; with matching keys, a reader can swap in `\bibliography{references}`. Web addresses are `\url` links, which xurl breaks anywhere. The escapers follow LaTeX typography: an en dash in a number range, a tie before a citation, `\@` after a capital that ends a sentence, a word space after an abbreviation, and `\ldots` for three dots. AU Passata is used only where Aarhus University's `AUPassata.sty` is installed (`\IfFileExists`), with TeX Gyre Heros otherwise; the font is never shipped, as the university shares it only from its own site.

The goal is zero errors, LaTeX warnings and overfull boxes with pdflatex, and no chktex warnings on the golden files. What remains in a real run is cosmetic: an underfull line in a narrow justified column (the golden systematic paper has one, in its one-line rationale), and chktex's dash warning on a run id such as "11620d0f-143e", which is a name, not a range.

### The appendix and PRISMA 2020

The tables of included studies follow the references, on a new page headed "Appendix": Table A.1 (included studies), A.2 (extracted data) and A.3 (MMAT), each with its note. `ReviewPaper` holds them in its `AppendixLatex` slot, which `PaperLatex.Build` writes after the bibliography only when it is not empty, so the multivocal main.tex has no appendix. Section 3 keeps its text, flow diagram and charts, and its text ends with `MethodsSectionWriter.AppendixPointer`, a sentence naming the appendix tables, so the results still lead to the study characteristics and risk of bias (PRISMA 2020 items 17 and 18); the paper page uses the same sentence and order. Table A.1 opens with a "Ref." column holding each reference number as a `\cite`, printed [n], as A.2 and A.3 do; its six column widths add up to six, so it is as wide as the text. Its "Source" column uses the paper page's database names (`CategoryLabel`: arXiv, Semantic Scholar, Google Scholar).

Every part of the PRISMA 2020 checklist a run can report is written in code from its ledger, and what the tool does not do is said, never claimed. The flow diagram continues past screening. Every study included at screening is a report sought for retrieval. One whose full text could not be read is counted in the box "Full text not retrieved, so assessed on the abstract", with reasons grouped from `FullTextSources` (shown only when they add up to the count), and is kept and read from its abstract. The box does not use PRISMA's "Reports not retrieved", because a reader would subtract those reports from the reports assessed (#1169). Every report sought is assessed for eligibility on title and abstract at screening, and none is excluded on its full text, because the tool decides eligibility once; the box says so. The method ends with "What this review did not assess" (`MethodsSectionWriter.NotAssessed`): no effect measures, statistical synthesis, heterogeneity or reporting-bias assessment (items 12 to 14), and the sensitivity check only when the run rated its certainty. After the seed studies, the appendix gives the search strategy per source (`SearchStrategyTable`, item 7): each search string as sent, the day, the records returned and the status, with a note on how each API takes the string and which limits applied. A source's top-up search of a string it already ran is marked "second search" in its row, and sources go by the names a reader knows (Scopus, arXiv, IEEE Xplore, not the API names), here and in the records per source (`SearchStrategyTable.ReaderName`, #1164). The paper ends, after the statements on AI use, with the PRISMA 2020 checklist (`PrismaChecklist`): 42 rows, one per item and sub-item, each naming and linking the section, table or figure that reports it, with a status and its reason (reported, in part, not done by the tool, not applicable, or for the authors). Registration, funding when the run recorded none, and competing interests are left to the authors. A structured abstract ([page 4](04-evidence-and-report.md#title-abstract-and-introduction)) gets its own table first among the appendix checklists, before RAISE, the PRISMA 2020 for Abstracts checklist (`AbstractChecklist`): the twelve items, the abstract part that gives each, and a status. Item 7 is in part, because the number of participants is not extracted; item 12, and item 11 when the run recorded no funding, are left to the authors; item 4 is in part when the day of the search was not recorded. PRISMA item 2 then reads Reported and points to that table. A run whose front matter failed, or an older run, has a one-paragraph abstract, no such table, and item 2 says it does not yet follow PRISMA 2020 for Abstracts.

The report page shows two of these parts from the same code: "What this review did not assess" as its last method section, and the AMSTAR 2 table with the four ROBIS domains at the end of its appendix (`SpecMatrixAmstar`, from `Amstar2Checklist.Rows` and `RobisDomains`, named by `PrismaReviewEngine.NamesFor`, which also numbers main.tex's appendix tables). The page does not show the search, seed, RAISE, PRISMA-S and SWiM tables, so it gives that table no number and says which table it is in main.tex.

### Where each part comes from

| Part of `main.tex` | Source |
|---|---|
| Title, abstract, rationale, objectives, synthesis overview, one `\subsection` per theme, discussion | `prisma-report.json` (`SynthesisSections` for the themes) |
| Synthesis methods (item 13d), coverage sentence | `prisma-report.json`, from `ThematicSynthesis.MethodsText` and `CoverageSentence` |
| The artifact: TikZ figure, Table 4.2 or a list | `PrismaReport.Artifact`, `ArtifactLatex`, `ArtifactBuilder.ToTikz` |
| Table 4.1, the evidence map | `ReviewState.ThematicSynthesis`, `EvidenceMapTable` |
| Methods sections, protocol and availability statements | `prisma-report.json`, from `MethodsSectionWriter`; the protocol statement (section 7.1) lists the research questions among the protocol's contents when the run has them |
| "Characteristics of the included studies" | `MethodsSectionWriter.IncludedSet`, then `MethodsSectionWriter.AppendixPointer` |
| Discussion subsections for items 23b to 23d, and the Conclusion | `EvidenceLimitationsItem`, `ImplicationsItem`, `FutureResearchItem` and `ConclusionItem` from `ReviewWriter.WriteClosingAsync`, checked like the discussion; `ReviewLimitationsItem` (23c) from `MethodsSectionWriter.ReviewProcessLimitations`. Older runs leave them empty, and the sections are left out |
| "Research questions" (first subsection of the method) and the answers opening the Conclusion ("RQ1. question" in bold, then the answer) | `ReviewState.ResearchQuestions`, `PrismaReport.ResearchAnswers`, built by `ConclusionSection`; absent without research questions |
| "Certainty of the evidence" in the method, the certainty summary and table in the results, the phrase after each answer | `SystematicCertainty.Assess` from `prisma-report.json`, the codebook and `extraction.json`; `CertaintyLatex`; also `certainty.json` |
| PRISMA flow diagram (TikZ) with retrieval and eligibility boxes | `PrismaFlowDiagram.ToTikz(PrismaFlowCounts.From(state))`; reasons for reports not retrieved from `FullTextSources`; a study with neither an abstract nor a full text is counted on its own line, not as abstract only (`PrismaFlowCounts.NoText`, #1183) |
| "What this review did not assess" (items 12 to 14), the method's last subsection | `MethodsSectionWriter.NotAssessed` |
| Year bar chart and pie charts | Computed from the included records; `LatexPie` |
| Appendix: Tables A.1 to A.3 | `SynthesizedRecords`, `ExtractionTables` |
| Appendix: seed studies, search strategy per source and, last, the PRISMA 2020 checklist | `SeedStudiesTable`, `SearchStrategyTable` from `SearchLogs`, `PrismaChecklist` from what the paper holds |
| Synthesis diagram | The TikZ block the model wrote in the draft, checked as [page 15](15-paper-and-latex.md) describes |
| Bibliography | The included records, in reference-number order |

Tables and the bibliography are sorted by `ReferenceNumber`, so they always match the `[n]` markers in the text.
