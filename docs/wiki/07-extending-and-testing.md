# 7. Extending and testing

This page is for the engineer who is about to change TraceableAI or test it. A review is only worth something if a reader can trust its record, so a change must never quietly break the audit trail or make a run impossible to repeat. The page gives the steps for the common changes and the code conventions. It then explains how the tests are built, how to run only the ones a change can affect, and the extra checks that guard the paper, the prose and the supply chain. The full map of folders is the "Where to make a change" table in `AGENTS.md`, also kept as data in `docs/change-map.json`.

## Common changes

### Adding a bibliographic source

A source is a class that implements `IAcademicSource`. It has a `SourceName`, a method `FetchPapersAsync(query, maxResults)` that returns `AcademicPaper` records, and `LastRawResponses`, the raw bodies of the last call. Always fill the raw responses: they show later what the search returned on the day.

Write `XyzSource.cs` next to the other sources. For an open API, use `OpenSourceHttp.GetStringAsync`, which handles retries and the `User-Agent`. Read fields with `SourceJson` and links with `SourceJson.Web`, so a field of the wrong type counts as missing and a link that is not http(s) is dropped. Fill `Doi` and `PdfUrl` when the API offers them. The DOI drives de-duplication and citation chaining, and the PDF link is tried for the full text. Then add an entry to `SourceCatalog` with a key, a display name and the kind of API key it needs. Add the key to the `switch` in `CreateSource` (`Pipeline/PrismaReviewEngine.Helpers.cs`), and, if it needs a key, to `GetSourceAvailability` in the same file. Last, add a parser test with a saved real response, like those in `OpenSourceAdapterTests.cs`, and a seed answer to `Security/FsFuzz.Seeds.cs` so the [fuzzer](#fuzzing) covers it.

### Changing a prompt

Screening decisions are cached for 90 days under a key that holds `ScreeningPromptVersion` and a SHA-256 of the prompt's fixed text (`PrismaReviewEngine.Screening.cs`, `Llm/PromptTemplate.cs`). The multivocal screening, quality, extraction and formal appraisal keys do the same, each with its own version. An edited prompt therefore misses the cache even with the old version. **Still raise the version whenever you change a screening prompt**, because the version is what the ledger records.

`Llm/PromptTemplateVersionTests` pins every such version to a fingerprint of its text in `Llm/Golden/prompt-versions.txt`, and fails when the text changes but the version does not. After raising the version, run the tests with `UPDATE_GOLDEN=1` to add its row. `Llm/Golden/screening-prompts-systematic.txt` and `screening-prompts-multivocal.txt` show both reviews' screening prompts with placeholders, so a change to the steps they share shows in one diff.

The search cache key has its own version, `"search-v1"` in `FetchPassAsync`; raise it if you change how search responses become records. The keys for extraction, coding, the codebook, the citation check and the repair sense check hold the whole prompt, so any change is a new call. The outline and report prompts are not cached, but the prompt hash in `llm-calls.json` changes, so runs before and after can be told apart. The screening prompt lives only in `ScreenPaperAsync`, which the evaluation tool also calls. Keep it that way, so the tool measures what the app does.

### Adding a model step

Wrap the call in `using (LlmStage.Begin("your-stage"))`, so `llm-calls.json` records it under its own name. If it takes noticeable time, call `ReportProgress` with its step, so the progress bar keeps moving. If the prompt holds the reviewer's query, objective or criteria, add `PromptSafety.ReviewerInputNotice`. Put text from papers inside `PromptSafety.Wrap(...)` and add `PromptSafety.DataOnlyNotice`. For a structured answer, use `LlmJson.GetAsync<T>` with a validation function and `JsonMode(temperature)`: it asks for JSON, checks it in code, and gives the model one chance to fix a bad answer. Check any quote with `CitationSupportChecker.QuoteOccursIn` rather than trusting it. Use temperature 0 for anything that decides or extracts. Save what the step produced to the run folder, and list the file in the module's `ArchiveFiles`, or in `RunArchive.CoreFiles` when every run has it, so it lands in the archive and its manifest.

### Adding a kind of review

Each kind of review is a module in `Modules/<Name>/` that implements `IReviewModule` (`Pipeline/ReviewModule.cs`) and is listed in `ReviewModules.All`. The module declares its cards for the start page. Give a new card a place in `StartPageOrder` in `Pipeline/ReviewMethod.cs`, and keep `Available: false` until the module can run it, so it stays out of sight in production. A variant of an existing review, such as the rapid review, is a new card on that module, not a new module. Files only one module uses go in its folder; anything two modules share goes in a stage folder. A module is done only when it passes the [module test kit](#the-module-test-kit). The order of the work is in [docs/roadmap/review-modules.md](../roadmap/review-modules.md).

### Adding a field to the ledger or the report

Add a property to `ReviewState`, `ReviewStats`, `ScreeningLog` or `PrismaReport`. Never rename or remove one: the ledger is read back from JSON, and older runs would lose that data. If the field is a count in the PRISMA flow, update `PrismaFlowCounts` and make sure `IsConsistent` still holds.

### Changing the landing page or other components

The CSS is compiled ahead of time. After changing a `.razor` file, run `npm ci` once and then `npm run build:css` in `AuBtechReviewAgent`, and commit `wwwroot/css/tailwind.css` with the component. Tailwind reads class names from ordinary text too, so even a wording change can change the CSS; the CI job "Compiled CSS matches components" catches a forgotten build. Never build a class name from a variable (`"bg-" + colour`), because Tailwind cannot see it.

### Adding a term to the glossary

Add an entry to `Glossary.All` in `Glossary.cs`: a key, the term, and one or two plain sentences. Use it with `<Term Key="your-key" />`, `<Term Key="your-key">other words</Term>`, or `<Term Key="your-key" Icon="true" />` for a small "?" after a label; add `Below="true"` near the top of a scrolling panel. The term appears on `/glossary` by itself, and a test fails when a component uses a key that does not exist.

### Checking accessibility locally

Start the app with `dotnet watch` in `AuBtechReviewAgent`. Then, in `tools/a11y`, run `npm ci`, `npx playwright install chromium` and `node axe-check.mjs`; `CHROMIUM_PATH` points the checks at an installed Chrome instead. Also try every changed page with the keyboard only: focus must always be visible, and Escape must close what it opened. [Page 13](13-accessibility.md) explains how the app meets WCAG 2.2 AA. The checks in the folder are these.

| Script | What fails it | Settings |
|---|---|---|
| `axe-check.mjs` | A serious or critical axe-core problem on a public page. Each page is opened asking for less motion, with animations at rest | `BASE_URL` (default `http://localhost:5038`), `A11Y_PAGES` (default `/,/review,/metrics,/glossary`) |
| `print-check.mjs` | A page printed as "Print or save as PDF" that is cut to one screen, prints the top bar or has no title | `PRINT_PAGES`, the least A4 pages per page (CI: `/design/report=3,/about=1`); `PRINT_OUT`, a folder for the PDFs |
| `paged-check.mjs` | On the sample report, at 809, 1100 and 1440 px, with test sections added in its own tab: a heading without two lines of its text on its page, a line in a footer, a diagram across a page edge, or nothing that needed breaking | |
| `fit-check.mjs` | New review at 1366 × 768 and 1440 × 900, empty and with "Try an example": a shown `data-fit-control` under 44 px high. It prints how far `<main>`, the only scrolling element, scrolls | `FIT_STRICT=1` fails when a size scrolls; `FIT_SHOTS=1` and `FIT_HTML=1` print each screen as base64 JPEG between `FIT-SHOT-BEGIN` and `FIT-SHOT-END`, or the HTML gzipped, into the log. CI sets the first two |
| `smoke.mjs` | A main page that does not load, a live connection that never starts, a dead button or a console error | `BASE_URL` |
| `cta-check.mjs` | A broken call to action on the report pages of a finished systematic and multivocal run, as owner and as reader | `CTA_KEYS` |
| `report-axe.mjs` | A serious or critical problem on those report pages as a reader, in both themes, as opened, with every section unfolded, and with the first citation's card open | `CTA_KEYS` |
| `embed-check.mjs` | The widget at `/embed/review` not shown in a page of an origin `Embed:AllowedOrigins` lists, or shown in one it does not | `BASE_URL` |

The fit check writes into the job log because the screenshot artifact cannot be downloaded where pull requests are reviewed; cut a screen out and decode it. The HTML lets you try a layout on a static copy with a rebuilt `tailwind.css`.

The link and button check needs finished runs. With `CTA_SEED_DIR` and `CTA_SEED_KEYS` set, `CtaSeedTests` seeds the workspace with the module kit's fake run of each kind, and the keys file gives each run's id and edit key. Every same-origin link must answer 2xx. External links must be absolute and well formed, none may be `javascript:`, every web address in a reference must be a link, and a `#` link must point at an id on the page. It opens every `<details>` and clicks the safe buttons (a citation, Copy link, Print, the copy buttons) with no console error. On the systematic report the self-check table must be closed, have ten rows, open its evidence and have no rounded corners. For the reader it prints to PDF, where every link must be an absolute web address and the front page must link to the report, the archive and the protocol.

In CI, `tools/a11y/run-checks.sh` runs the checks against one app in four lanes side by side: axe-core with the print and paged checks; the smoke test with the fit check; the link and button check with `report-axe.mjs`, both running even when the other fails; and the embed check on two ports of its own. Each lane's log is shown as a group, and the step fails when any lane fails. Packages and Chromium install while the fake runs are seeded and the app starts. No check changes what another reads, so a new check that does needs its own app. Run the script locally with the app running and `CTA_KEYS` set.

## Code conventions

**Short files.** No file is longer than 300 lines: code, tests, docs, workflows, Python tools and data. `Support/FileLengthTests.cs` reads the files git tracks, so run folders and build output never count. The exceptions are files nobody writes by hand: the SCImago rankings in `ScimagoData/`, `package-lock.json`, the vendored `wwwroot/lib/`, the compiled `tailwind.css` and the golden files in `Report/Golden/`. A docs-only pull request runs it too, with the other doc tests. Split a long file by responsibility (partial classes, child components, a `.razor.cs` code-behind), and first add tests where its tests are thin, so the same tests pass before and after.

**Comments at the top only.** A code file has one short header comment: what it is for, the rules it keeps and its sources, such as an issue, a standard or a paper. Methods, properties and lines get no `///` or `//` comments. A name that needs a comment needs a better name, and the reason for a line goes in the header, the commit message or the wiki. Every code file of the app follows the rule, and `CommentRuleTests` keeps it so: it fails on a `///` line anywhere, or a `//` line below the header, and skips text inside raw string literals such as the code examples on the API docs. A Razor file has at most one `@* *@` header, right after its directives, and no `//` or `///` lines in its `@code` block; `CommentRuleTests` checks the Razor files too.

**Extend a test before you add one.** This is a standing rule for everyone who works on the repository, people and agents alike. Before you write a test, look for an existing test that covers the same code, and extend it to cover the new case: add a row to a `[Theory]` (`InlineData` or `MemberData`), add an assertion to an existing fact, or widen a fake. Rewrite an existing test when that is what makes the new case fit. Write a new test only when no existing test fits, and then prefer a `[Theory]` that can grow. Near-identical facts that differ only in their input belong in one `[Theory]`, as `CitationValidatorTests` shows. A pull request says which tests it extended and why any new one was needed.

**No unused private members.** `.editorconfig` makes IDE0051 (unused private member) and IDE0052 (private member never read) warnings, and both project files set `EnforceCodeStyleInBuild`, so `dotnet build` reports them. Remove the member.

**Small commits.** A commit changes at most three files (a commit that renames a file may change more, so the rename and its mentions go together), builds and passes the tests on its own, starts with `(feat): `, `(fix): `, `(add): ` or `(docs): `, and ends with the line `Co-Authored-By: Philip Lau <philip15@live.dk>`. A pull request has at most nine commits, merges not counted. The release check job runs `tools/ReleaseCheck/commit_rules.py` on every pull request and fails on any commit that breaks a rule; a rename counts as one file, and Dependabot's pull requests are not checked. Run it before you push: `python3 tools/ReleaseCheck/commit_rules.py origin/master..HEAD`.

## Tests

All tests are in `AuBtechReviewAgent.Tests` and run offline, with no API keys. `Support/NoNetwork.cs` enforces it: it listens on .NET's `HttpHandlerDiagnosticListener`, which announces every request a real `HttpClient` handler is about to send, and throws for any address not on this machine, so the code under test sees a failed request. Loopback stays open for tests that start a server. Run everything with `dotnet test` from the repository root, or only [the affected tests](#running-only-the-affected-tests).

The engine has test hooks, so a whole review can run against fakes. `ChatFactory` replaces the model, usually with `FakeChatService`, which answers by matching text in the prompt. `SourceFactory` replaces the sources (`PipelineTests.FakeSource`), `CitationGraphFactory` replaces OpenAlex for chaining, `FullTextFetcher` the PDF downloads and `ReferenceLookup` the reference lookups. `Cache` replaces the cache (`ReviewCache.Disabled` by default in tests), and `WorkspaceRoot` points the run folders at a temporary directory that `TestFolders.TryDelete` removes.

Tests sit in folders named after the code they test, so the tests of `Screening/` are in `AuBtechReviewAgent.Tests/Screening/`. Whole runs are in `Pipeline/` (`PipelineTests.cs`, `PipelineFeatureTests.cs`, `CancelRunTests.cs`), the fakes and repository checks in `Support/`, the attack set and the fuzzers in `Security/`, and the client packages in `Clients/`. `DocPathsTests.cs` checks that every file or folder the docs name in backticks exists. It also checks every link in every Markdown file git tracks: a relative link must lead to a tracked file or folder, and a `#anchor` into a Markdown file must match one of its headings. Anchors follow GitHub's rules: lower case, punctuation dropped, each space a hyphen, and `-1`, `-2` for a repeated heading. A link inside code is not checked, and a link that starts with a slash is read from the repository root. `RealRunRegressionTests.cs` holds cases from real runs that went wrong; when you fix such a bug, add its input there.

`Security/SecuritySmokeTests.cs` walks through the real app as an attacker would. Run ids shaped like paths answer 404 and give no file. A body over `ApiEndpoints.MaxBodyBytes` is refused and leaves no run folder. An instruction in the objective is refused until accepted, then kept in the ledger (`InputFlags`) and `protocol.md`. A paper that demands inclusion is flagged and still excluded. When a defence changes, this test should still describe what an attacker meets.

Most tests take milliseconds. The tests in `Api/`, `Mcp/` and `ApiDocsPageTests.cs` start the whole app, so they share one collection that runs after the rest. They wait with `ApiTestHost.WaitForFinishedStatusAsync`, which looks every 20 ms, so add no waits of your own. `dotnet test` reports wall-clock times, and a busy machine can make a quick test show tens of seconds, so time a class alone (`--filter "FullyQualifiedName~.TheClass"`) before hunting for a cause.

### The module test kit

The module test kit (`Modules/ModuleKit.cs`, `Modules/ModuleKitTests.cs`) checks the rules of `AGENTS.md` for every kind of review. It runs each module end to end with a fake model and a poisoned fake source that carries an instruction for the model and a `javascript:` link, with a distinctive server key. Every accepted citation must rest on a verified quote. The code-written parts of the report must equal what the code writes from the ledger. `run.json` must name the module, and every file of the run folder must be in the archive. The injected text may reach the model only inside the untrusted-text markers. No key may be in the archive, and the report may link only http(s) addresses. Rule 4, on prompt versions, is left to each module's own tests.

Every module in `ReviewModules.All` needs an entry in `ModuleKit.Runners`; a module with an available card must be runnable, with its key in the `InlineData` of each rule. The multivocal kit run goes from plan to checked paper through `MultivocalRunner`, as the server runs it. One source's summary and kept page carry the instruction, another's address is the `javascript:` link, and the code-written parts are the method sections and data text in `main.tex`. Each kit run names the stage its run header ends at (`KitRun.FinishedStage`).

### Running only the affected tests

The whole suite takes about a minute on CI, while most changes touch one folder. `tools/test-scope.sh` reads the files a git range changes, by default `origin/master...HEAD` plus uncommitted and untracked files, and prints `ALL`, `NONE` or a `dotnet test --filter` naming the test classes. On standard error it says why, file by file. On Windows, `tools/test-scope.ps1` runs it in Git for Windows' bash.

| Command | What it does |
|---|---|
| `tools/test-scope.sh --run -- --no-build` | Runs the chosen tests on a build you made; anything after `--` goes to `dotnet test` |
| `tools/test-scope.sh --base origin/feature-x` | Measures from `git merge-base origin/feature-x HEAD`, so a long-lived branch ignores what it inherited; cannot be combined with a range |
| `tools/test-scope.sh HEAD~1..HEAD` | Only that range |
| `tools/test-scope.sh --paths` | Reads changed paths from standard input; the tests use it |

The table shows how a changed file is mapped.

| Changed file | Tests that run |
|---|---|
| Docs only: any `.md`, `docs/`, `LICENSE`, `NOTICE`, `CITATION.cff` | The doc tests: `DocPathsTests`, `FileLengthTests`, `WikiDocsTests`, `WikiPagesTests`, `LlmsTxtTests` and `MetricsExportTests` |
| `Api/`, `Evidence/`, `Mcp/`, `Runs/`, `Screening/`, `Search/`, `Sources/`, `Web/` | The test folder of the same name |
| `Components/`, `Styles/`, `wwwroot/`, the npm and Tailwind files | `Web/` |
| `Modules/<Name>/` | The module's test folder `AuBtechReviewAgent.Tests/Modules/<Name>/` with its subfolders, test files beside it whose name starts with the module's name, and every test file that names a type or component the module declares. A file in a stage subfolder of the module counts the same |
| A test file | Its own classes, and every test file that names a class it declares |
| `.github/`, `tools/a11y/`, `tools/ReleaseCheck/`, `tools/ScreeningEval/`, `tools/Benchmark/`, `deploy/`, `Dockerfile`, `styles/`, `.vale.ini` | Only the set that always runs (their own CI jobs check them) |
| `Llm/`, `Pipeline/`, `Verification/`, `Synthesis/`, `Report/` | Shared code: the test folder of the same name, `Pipeline/` and `Report/` (and `Synthesis/` for `Verification/`), and every test file that names a type the changed file declares |
| `tools/test-scope.sh`, `tools/test-scope.ps1` | `TestScopeTests` |
| `Program.cs`, the project files, the helpers in `AuBtechReviewAgent.Tests/Support/` (a `*Tests.cs` file there is a test file), a removed test or shared file, or any file not in the map | The whole suite |

Whenever any test runs, the module kit (`ModuleKitTests` and every test that runs a fake review through `ModuleKit`, `FormalKit` or `LivingKit`), `FileLengthTests`, `CommentRuleTests` and the attack set in `Security/` run too, and the doc tests join them when docs changed alongside code. The doc tests are the list `doc_tests` at the top of the script; add a test there when it reads the docs. The script finds test classes by reading the test files, so there is no list to keep, and `Support/TestScopeTests.cs` checks the map against the folders. The map is also data in `docs/change-map.json`. `tools/ReleaseCheck/test_change_map.py` fails on every pull request where that data, the `AGENTS.md` table, the folders git tracks, the table above and the script disagree, so add a new folder of `AuBtechReviewAgent/` there too.

The tests that run git (`TestScopeTests`, `DocPathsTests`, `FileLengthTests`) start it without `GIT_*` variables through `Support/GitEnvironment.cs`, so a temporary repository stays apart from yours even inside `git rebase -x`. A new test that starts git calls `.WithoutGitVariables()` on its `ProcessStartInfo`. Start a per-commit check such as `git rebase -x "dotnet test ..."` with `unset GIT_DIR GIT_WORK_TREE GIT_INDEX_FILE GIT_PREFIX;` in front.

### Where a change is checked

On a pull request, "What changed" asks `tools/test-scope.sh --kind` whether the change is docs only. Build & Test runs on every pull request: on a docs-only one it builds and runs only the doc tests, which takes a few minutes, mostly the build. The CSS, paper and accessibility jobs run only when code changed. The release check job also checks the commits against the house rules. Master runs the whole suite; [page 17](17-operations-and-deployment.md) has the rest of CI.

```mermaid
flowchart LR
    L["Your machine<br/>build, test-scope.sh"] --> W["What changed<br/>code or docs only?"]
    W -->|code| B["Build & Test<br/>affected tests"]
    W -->|docs only| D["Build & Test<br/>doc tests"]
    W -->|code| C["Compiled CSS"]
    W -->|code| X["Compile main.tex,<br/>Accessibility"]
    W --> R["Release check<br/>Python tests, commit rules"]
    W -.->|golden papers, styles| V["Prose (Vale)<br/>not blocking"]
    B & D & C & X & R --> M["Master<br/>whole suite, Scorecard"]
```

## Fuzzing

Crafted tests cover only the inputs someone thought of, so fuzz tests draw random input and check what the code promises for any input. Two harnesses share their vectors. The seeded generator in `Security/Fuzz.cs` builds strings from lone surrogates, zero-width, bidirectional and tag characters, controls, marker look-alikes such as `<<<` and their full-width forms, and mixed scripts. Each of its properties runs for one second. A failure names the seed and prints the input as C# escapes. `FUZZ_SEED=123456 dotnet test --filter FullyQualifiedName~InputGuardFuzzTests` runs just that case again, and `FUZZ_SECONDS=60` searches longer before a release.

FsCheck 3.6.0 and FsCheck.Xunit 3.6.0, referenced only by the test project, add shrinking: a failing input is cut to the shortest one that still fails, such as `"[5–3]"`. `Security/FsFuzz.cs` draws pieces with `Fuzz.Piece` and adds a pool for the paper: LaTeX special characters, TeX primitives, `^^` sequences, citation markers, addresses, placeholder look-alikes and noncharacters. Each fuzzer mutates real-shaped input and shrinks back towards it; the file headers in `Security/` list the mutations. Each property runs a fixed number of cases. `FSCHECK_MAXTEST=100000` searches longer, and `FSCHECK_REPLAY` set to the "(seed, gamma, size)" a failure prints runs that case again.

| Target | Tests | What must hold for any input | Cases |
|---|---|---|---|
| `ReviewInputGuard.Clean` | `InputGuardFuzzTests` | No exception, no control or format character except a joiner between two non-ASCII characters, no `<<<` or `>>>`, Unicode form KC, and the same text when run again | 1 s |
| `HiddenText.RemoveInvisible`, `PromptSafety.Wrap` | `HiddenTextFuzzTests` | No invisible, soft hyphen or tag character left; `Wrap`'s markers stay its own | 1 s |
| `KeyCleaner.SanitizeApiKey` | `ApiKeyFuzzTests` | Only letters, digits and `. _ - :`, or nothing | 1 s |
| `PaperLatex.Escape`, which every outside text passes on its way into main.tex | `Report/PaperLatexFuzzTests.cs` | Escaped text, and text escaped twice, passes `Report/LatexSafety.cs`; every address is exactly one link; plain words are unchanged | 3,000 |
| `ReviewWriter.NumbersIn`, `ReviewWriter.ResultFigures`, `PaperSelfCheck.NumbersOf` | `NumberReaderFuzzTests`, with numbers from `FsFuzz.Spelled` in digits and British English words | Digits read as their value; a count the run knows is never a result figure; words give the first two nothing by design; the self-check reads digits or words and reports a wrong count under the value written | 2,000 |
| `LlmJson.GetAsync` | `Llm/LlmJsonFuzzTests.cs` | An object the validator accepts, or one send-back ending in `LlmOutputException`; never another exception or a hang | 500 |
| Parsers of arXiv, OpenAlex, Crossref, Semantic Scholar, IEEE Xplore and ScienceDirect | `Sources/SourceParserFuzzTests.cs` | Records or the declared error (`JsonException`, `XmlException` for arXiv), and only http(s) links | |
| `MermaidSanitizer`, `PdfVisibleText` | `Sources/MermaidPdfFuzzTests.cs` | Nothing or a diagram with a known header, the same when cleaned twice; no exception on a damaged PDF that PdfPig accepts | |
| The public API and the MCP server | `Security/ApiFuzzTests.cs` | No 5xx; every error a problem answer with a status `/openapi/v1.json` lists; a start without a usable key starts nothing; a cancel with another key gets 401, 403 or 404 | 200 |

`LatexSafety` reads escaped text as TeX would. It accepts only the commands the escaper writes: the escapes of special characters, `\textit`, `\cite` of reference keys, `\url`, `\allowbreak`, `\ldots`, the maths letters of `LatexText` and the dagger of an unconfirmed citation. Anything else fails: another command, an unescaped `{ } $ & # ^ _ ~ %` or backslash, `^^`, `$$`, a double superscript, unbalanced braces or maths, or a backslash inside `\url`.

The API fuzzer names the test host's two runs by tokens such as `{A}` and `{keyB}`, so a shrunk request pastes into an ordinary test. `Security/ApiFuzzTarget.cs` starts the app once per property and gives every call a new client address. The client folds a dot-segment path before sending it, so the properties judge the path sent (`ApiAnswer.SentPath`). A key over 120 calls a minute gets 429 on any operation, which the API description lists for each, as `ReviewApiLimitTests` checks; since that limit counts before routing, a request carrying a key may get 429 in place of its own answer, and the properties accept it. At 100,000 cases run one property at a time, about two minutes each; all together crashed the test host.

The same tools check the review's bookkeeping. `Support/LedgerGen.cs` builds random but valid ledgers whose counters balance, codebooks with unplaced studies and code ids in mixed case, and cited texts with numbers and ranges, some outside the reference list. The bookkeeping facts run FsCheck properties over them, each kept beside the example it grew from: the PRISMA flow adds up and the diagram and methods text print the ledger's counts (`GroundingAndFlowTests`), every included study is in a theme or left out with a reason (`ThematicSynthesisTests`), every marker left points to a reference (`CitationValidatorTests`, `CitationSplitTests`), each count agrees with its noun (`MethodsGrammarTests`), the reasons a full text was not read add up to the records without one (`GroundingAndFlowTests`), exactly the sentences with more than three references are sent back, and the soft send-backs keep their budget and never fail a last try (`CitationLoadTests`, issue #1016). They run 200 to 1,000 cases and add about two seconds; `FSCHECK_MAXTEST` searches longer, and a failure prints its seed.

The faults found are fixed, and their shrunk inputs are kept as ordinary tests.

| Area | What the code does because of it | Kept in |
|---|---|---|
| main.tex | A backwards citation range stays text; `^` in an address is `%5E`; addresses wait behind an unbreakable placeholder while markers are tidied; adjacent superscripts join, `$^{66}$`; U+FFFE prints "?" | `PaperLatexTests` |
| Numbers | The self-check reads number words up to 999,999, such as "one hundred and five". A comma before exactly three digits is a thousands separator (`ReviewWriter.DigitsPattern`), so "0,5" is a decimal and "2,019" a count. By design, four digits from 1900 to 2099 are a year, so "2017 records" is not checked | `PaperSelfCheckNumbersTests`, `FigureGuardTests` |
| Model answers | `LlmJson.ExtractObject` turns a raw lone surrogate into U+FFFD, so a quote holding it no longer matches; an escaped one is sent back as invalid JSON | `LlmJsonNullTests` |
| Sources | A link that is not http(s) is dropped (Crossref falls back to the DOI link, Semantic Scholar and OpenAlex to their own page). `Sources/SourceJson.cs` reads a mistyped field, a fractional number, a lone surrogate or a non-object root as missing and keeps the other records, also in OpenAlex chaining. arXiv is read with DTD processing prohibited. `MermaidSanitizer` drops a statement that cleans to nothing | `Sources/HostileAnswerTests.cs`, `MermaidSanitizerTests` |
| API and MCP | `/mcp` answers 415 or 400 with a problem for a missing or wrong content type, unknown charset or mistyped parameters (`McpSetup`). Every error of `/api/v1` and `/mcp` without its own body gets a problem answer (`ApiProblems.Plain`), every answer says `no-store`, and the start declares its 415 | `ReviewApiTests`, `ReviewMcpTests` |

Fix a real fault in its own commit, and add the seed's string or the shrunk input to the code's ordinary tests, as `HiddenTextTests` and `ReviewerInputHiddenTextTests` do.

## Mutation testing

A mutation tool makes small changes to the code, one at a time, and checks that a test fails for each. Stryker.NET was run once on the citation check and repair in `Verification/`. The result, how to repeat it and why it does not run in CI are in [docs/mutation-testing.md](../mutation-testing.md). Run it by hand before a large change to `Verification/`, and turn what it finds into ordinary tests.

## Supply-chain checks

OpenSSF Scorecard (`.github/workflows/scorecard.yml`) scores the repository on every push to master, weekly, and when branch protection changes. Findings appear under Security, Code scanning, and the score feeds the README badge. Fix a finding when that is cheap; otherwise write it and the reason it is accepted here. Accepted today: none yet; the first run on master sets the baseline. Allstar is not set up, because it needs its GitHub app installed.

Every action is pinned by commit hash with the version in a comment, and `test_workflows.py` refuses one pinned by tag. Every workflow is read-only at the top, so a job that needs more asks for it, as the wiki job does. The Dockerfile's two base images are pinned by digest beside the `10.0` tag; Dependabot proposes new digests and ignores major versions, and `docker-check.yml` builds the image when its inputs change.

Releases are signed without keys, which Scorecard's Signed-Releases check looks for. In `release.yml`, the `app-zip` job publishes, zips and hashes the app and signs SLSA build provenance (level 2) with `actions/attest-build-provenance`. It attaches the zip, a `.sha256` file and the bundle, named `.intoto.jsonl` because Signed-Releases gives that name full marks. The `docker-image` job attests the image the same way. Only these two jobs hold `id-token: write`. Readers check a download with `sha256sum --check` and `gh attestation verify`, for the zip and for `oci://...`, as "Checking a download" in `CONTRIBUTING.md` says. None of this runs before a tag, so after a change here, verify the next release's files.

| Ruleset on master | What it asks | Bypass |
|---|---|---|
| "checks on master" | No force push or deletion; a pull request merges only when Build & Test and the compiled CSS check pass on a branch up to date with master | None |
| "protect master" | Two approvals, one from a code owner (`.github/CODEOWNERS`), approval of the last push, stale approvals dismissed | Repository admins, so the maintainer can merge on a green build |

That bypass makes Scorecard's Branch-Protection stop at 9. Code-Review stays at 0 with one maintainer, since only another person's approval or merge counts, not a bot's or an AI's. Both are accepted for now; a second human reviewer would raise Code-Review.

## Checking the paper

Two checks read the paper through the golden files, which the golden tests keep equal to what a run writes.

**Compile main.tex.** The CI job `latex` in `ci.yml` installs TeX Live from Ubuntu, with the downloaded packages kept in the Actions cache so a slow mirror costs little and the job stops after 45 minutes (#1310), and compiles each `AuBtechReviewAgent.Tests/Report/Golden/*-main.tex`, systematic, rapid, living and multivocal, twice with `pdflatex -no-shell-escape -halt-on-error`. A failed compile, an undefined reference or a missing character fails the build. It runs when code changes. Locally, copy a golden file to an empty folder as `main.tex` and run the same command.

**Check the prose.** The workflow `prose.yml` runs Vale 3.30 on both golden papers when `.vale.ini`, `styles/`, a golden paper or the workflow changes. Vale reads LaTeX itself. `.vale.ini` turns on the style `TraceableAI` for `.tex` files, and its rules are in `styles/TraceableAI/`, one YAML file each. Vale names a rule by style and file, so `SentenceLength.yml` reports as `TraceableAI.SentenceLength`.

| Group | Rules |
|---|---|
| Mirror a C# validator, named in the file's comment, to show what still gets through | `TraceableAI.SentenceLength` (over 30 words), `TraceableAI.ProofVerbs`, `TraceableAI.StrongClaim`, `TraceableAI.BarePassive`, `TraceableAI.HedgedAbsence`, `TraceableAI.NumeralOpening` |
| Signs of model-written text from Wikipedia's "Signs of AI writing" (CC BY-SA) | `TraceableAI.AIVocabulary` ("delve"), `TraceableAI.Puffery`, `TraceableAI.SuperficialAnalysis` (", highlighting the importance of"), `TraceableAI.NegativeParallelism` ("not only ... but"), `TraceableAI.VagueAttribution`, `TraceableAI.FormulaicConclusion` ("despite these challenges"), `TraceableAI.DidacticDisclaimer` ("it is worth noting"), `TraceableAI.ChatbotLeftover` ("I hope this helps"), `TraceableAI.EmDash` |
| A word list no C# validator holds yet | `TraceableAI.Overclaim` |

The second group's lists leave out words a review uses plainly, such as "key", "robust" and "crucial". Title case and the rule of three are not rules: the paper's headings are title case on purpose, and a list of three cannot be told by a pattern. Three patterns are also a soft check in C# (`ReviewWriter.StockPhrases.cs`, [page 12](12-thematic-synthesis.md)). `TraceableAI.EmDash`, `TraceableAI.StrongClaim` and `TraceableAI.FormulaicConclusion` are suggestions; the rest are warnings. Each finding is annotated on its line and counted per rule in the job summary. The check does not block yet; it will once the golden files are clean. To add a rule, write a YAML file in `styles/TraceableAI/`, name its source in its one top comment, and add a faulty sentence to `styles/examples.tex`; the job fails when a rule finds nothing there. Locally, run `vale AuBtechReviewAgent.Tests/Report/Golden/systematic-main.tex` from the repository root.

## Measuring screening accuracy

Two tools, run by hand rather than in CI, measure a run's choices against human reviewers.

`tools/ScreeningEval` runs the app's first screening prompt over a dataset with human inclusion decisions, such as an ASReview-format CSV from the SYNERGY collection. It reports recall, precision, specificity, F1 and Cohen's kappa, and every paper the model missed. Usage is in the top comment of `tools/ScreeningEval/Program.cs`. It needs a real API key and costs one model call per paper. Give it `--topic "..." --questions "first | second"`, and it builds the subject as a run does (`ScreeningEvaluation.Subject`, which calls `SubjectCheck.ReviewSubject`), so it measures the prompt a run sends; without them it warns that its prompt lacks the subject check.

`tools/Benchmark/` compares a finished run's archive with a published review from `docs/benchmark/`:

```bash
python3 -I tools/Benchmark/compare.py --review docs/benchmark/<file>.json --archive <run.zip> --out report.md
```

It matches the review's included studies to the run's records by DOI or title, with a similarity match for typos that the report lists for checking. A title found inside a longer reference counts only when it is most of that reference's title, or when the record's year or first author also agrees (#1125). The Markdown report gives recall and precision against the review, and for each missed study the stage that lost it: never found, removed before screening, not screened, or excluded at screening, with the reason. Both figures are measured against the review, not the truth, since the review searched other databases. It uses the standard library only and makes no model calls; its tests run in the release check job. `tools/Benchmark/README.md` has the details.
