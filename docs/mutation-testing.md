# Mutation testing on Verification

Issue #625 asked for one mutation run on the citation check and the citation repair. The aim was to see which small changes to the code the tests fail to notice, and then to decide whether mutation testing should become a permanent check. This page records that run, what it found, what was fixed, and the decision.

## What was run

The run used Stryker.NET 5.1.0 on 28 November 2026, on master at af4d05b. It mutated the five files of `CitationSupportChecker` and `CitationRepairer` in `AuBtechReviewAgent/Verification/`, and ran each mutant against the tests that cover it. It took 51 minutes on the two-core cloud workspace.

Stryker cannot build the app as it is. It compiles the project itself, without the Razor source generator, so every Blazor page loses its injected properties and the build fails. The run therefore used a throwaway copy, kept outside git. That copy held the app without `Components/` pages, `Api/`, `Mcp/` and the few `Web/` files that need them, and the test project without the tests of those parts. That left 2,530 of the 2,825 tests, all of them passing. Two more test files were left out because they read the app's settings by path (`MetricsPricesTests`, `SupportStatementTests`). Neither of them tests Verification. To repeat the run, build the same copy inside the repository folder, so that tests which look for the repository root still find it. Then run `dotnet-stryker --project App.csproj -m "**/Verification/CitationSupportChecker*.cs" -m "**/Verification/CitationRepairer*.cs"` from the copied test project.

## The result

Stryker made 742 mutants in the five files. 264 did not compile and 45 were skipped, so 433 were tested. The tests caught 295 of them, a mutation score of 68 per cent. Table 1 shows the split by file.

| File | Caught | Survived | Not covered | Did not compile |
|---|---:|---:|---:|---:|
| `CitationSupportChecker.cs` | 76 | 14 | 0 | 17 |
| `CitationSupportChecker.Check.cs` | 125 | 43 | 4 | 39 |
| `CitationRepairer.cs` | 30 | 43 | 1 | 198 |
| `CitationRepairer.SecondPass.cs` | 40 | 17 | 10 | 6 |
| `CitationRepairer.Roles.cs` | 24 | 4 | 2 | 4 |

*Table 1. Mutants per file. Caught includes two that timed out.*

The 198 mutants in `CitationRepairer.cs` that did not compile matter more than the score. Most of them are in `RepairAsync`, the main repair loop, where Stryker could not insert its switches into the async lambda. So the repair loop itself was not tested by this run, and the score says nothing about it.

## What survived

Not every survivor is a missing test. Table 2 sorts the 138 survivors and uncovered mutants by what they change.

| What the mutant changes | Mutants | Needs a test? |
|---|---:|---|
| Behaviour a reader or the ledger would see, now held by new tests | 13 | Done in this change |
| Other behaviour that no test holds | 50 | Yes, issue #783 (and #782) |
| Words in the static `NounSlot` list | 26 | No: a Stryker artefact |
| Wording of the check and repair prompts | 23 | No |
| Wording of reasons written to the ledger | 11 | No |
| Order of results that are sorted again later | 8 | No |
| Model settings (temperature, JSON mode) | 4 | No: the fake model ignores them |
| Parallel calls and progress reports | 3 | No |

*Table 2. Surviving and uncovered mutants by kind.*

The 26 `NounSlot` survivors are not real. The list is a static field, and it is filled before Stryker switches a mutant on. Removing "and" from the list by hand makes `ACitationTheSentenceReadsThroughIsNotDropped` fail, as it should. The prompt-wording survivors are also expected. A test that pins the exact wording of a prompt would break at every rewrite and would protect nothing. The one exception is the notice that the paper's text is data (rule 5), which is now tested.

## What was fixed

The new tests are in `AuBtechReviewAgent.Tests/Verification/CitationCheckGapTests.cs`. Each one fails when its surviving mutant is put back, and that was checked by hand for all eight mutants they target. First, a second check that is worse than the first, or only as good, must not replace it. Before, the tests still passed when a worse second verdict with a found quote replaced the first one. Second, a verdict word the check does not know must count as unverifiable. Before, an answer like "strongly_supported" could have passed through unchanged. Third, the citation-check prompt must carry `PromptSafety.DataOnlyNotice`. Fourth, a positive verdict whose quote was not found goes to the repair only when there is full text to repair from. Fifth, a marker that keeps a reference, such as "[1, 2]" when only 1 is dropped, is not judged as dropped. None of these changes the code, so the systematic review behaves as before.

The smaller gaps listed in issue #783 are held too, by four more test files in the same folder. `SecondPassBranchTests.cs` and `RepairCleanupTests.cs` hold the second repair pass and the clean-up after a marker is removed: a sentence that is still not supported loses only its citation or is deleted, the two "not applied" cases are logged, and spaces, line ends and punctuation are tidied only when a sentence is deleted or a marker goes. `SupportCheckSecondCheckTests.cs` holds the second check: which results go to it, that it gets twice as many excerpts, that an upgraded result is marked as verified, that only an answer with a verdict is cached, and what is written when the model call throws. `SupportCheckThresholdTests.cs` holds the edges: 15 letters for a quote, 10 for each part of a quote with gaps, clauses of 3 and 4 words, and the 50-reference limit of a range. None of these changes the code either.

The run also found a fault. When a citation ends a clause after a word that needs a noun, the repair may drop it. "The gap is widest in [1]." then becomes "The gap is widest in.". This is issue #782.

## The decision

Mutation testing will not run on every pull request. A run takes most of an hour on CI-sized machines, it needs a cut-down copy of the app because Stryker cannot compile the Razor pages, and it could not reach the main repair loop at all. Most of what it reports is prompt wording that should not be pinned. It is worth running by hand, as described above, before a large change to `Verification/`, and its useful findings go into ordinary tests, as this change does. The smaller gaps from this run are listed in issue #783.
