# 20. Screening in the multivocal review

A multivocal review reads grey sources, such as web pages, repositories and posts, beside academic ones. There are far more of them, and many only mention a topic in passing. This page explains how the multivocal review decides which sources to keep. It screens every source once, strictly, and a second time only where it matters: when the first screening kept a source, was unsure or found something suspicious, and for a random sample that measures agreement. The systematic review's screening, which this one builds on, is on [page 3](03-search-and-screening.md).

The code is `MultivocalScreener` and its helpers in `Modules/Multivocal/`. Its decisions are kept in `multivocal-screening.json` ([page 19](19-multivocal-run-folder.md)).

## Prompts and models

The multivocal review uses the systematic review's screening steps (`ScreeningProcedure`) and answer format (`ScreeningAnswerFormat`), without the subject check and the criterion parts. Its two calls carry the same stages, `screening` and `screening-second`. With `Llm:FastModel` set they go to the fast model, inside the runner and outside it, and the second screening goes to `Llm:SecondScreenerModel` when one is set ([page 8](08-setup-and-configuration.md)). The cache key and the `Model` in `multivocal-screening.json` name the model that answers each stage, so a decision of the main model is never reused as the fast model's. The prompt versions are `grey-screening-v3` and `formal-screening-v3`, and the cache key holds a fingerprint of the prompt text as the systematic one does.

The first screening is stricter than the shared steps. It has its own (`MultivocalScreener.FirstProcedure`): it looks for positive evidence that the source's main subject meets the inclusion criterion, a passing mention is not enough, and it includes only with that evidence and no exclusion that applies. A record with no summary whose title gives no positive evidence is excluded for too little information, with low confidence. Low confidence gives it a second screening and marks it uncertain, so the reviewer sees it; if the second screener includes it, the disagreement keeps it. The second screener uses the shared steps.

## The size of a plan

A new plan looks at the top 20 hits of each search string (`MultivocalPlan.DefaultTopHits`). The paper the method follows looks at 100, and the reviewer can raise the number on the form, but every hit is screened, many twice, so a smaller start keeps a run cheap without changing the method. The same number bounds each string under the saturation rule, which searches the strings in order, up to that many hits each, until one adds no new source. The form therefore shows the field for both rules (`MultivocalPlan.UsesTopHits`), the protocol states it for both, and the ledger records the rule as applied with its number. Only evidence exhaustion ignores it.

The built-in example plan is small too: two grey search strings, three grey searches (Stack Exchange, GitHub and OpenAlex grey literature) and only the academic databases that need no key (OpenAlex, Semantic Scholar and arXiv). Its criteria are narrow. A source's main subject must be how an LLM agent's context is built, selected or managed; passing mentions, generic retrieval or vector-database tutorials, release notes, changelogs and repositories whose README explains no practice are excluded.

A search the guidelines name but the tool has not built, backlink snowballing for now, shows on the form as "not available yet" and cannot be ticked. `MultivocalPlan.Normalized` leaves it out of any plan and `Problems` names it, so no protocol promises it. A plan saved earlier keeps it, and its search records it as skipped, not built.

## Warnings about broad criteria

Broad criteria let in too much, so two checks warn about them in code, without blocking and without a model call. On the last planning step, `MultivocalCriteriaCheck` warns when the inclusion criterion is mostly a list of alternatives (five or more commas, semicolons, slashes or "or", with five words or fewer between them on average), when it holds a catch-all phrase such as "any source", "or a tool" or "practical experience", and when the exclusion criterion is empty or under eight words. During screening, `MultivocalPilotCheck` looks at the first 30 first-screening decisions of each pool, in ledger order. When more than half are includes, it writes a warning to `Warnings` in `multivocal-screening.json`, and the Progress tab shows it. The run is never stopped.

## Targeted second screenings

The systematic review screens every record twice. The multivocal review follows the rapid-review practice of single screening with a checked sample (`TargetedSecondScreening`, shared with the rapid review). A source gets a second, independent screening when the first screening included it, was unsure (low or medium confidence, no confidence given, or no summary to judge by), or found a strong flag with `PromptSafety.Scan`, a phrase aimed at the model. A weak mention such as "system prompt" stays on file but is not enough. A source also gets one when it falls in its pool's random audit sample.

The sample is 20% of each pool, rounded up, and at least 10 sources, so a pool of ten or fewer is screened twice in full. It is drawn from every source the first screening decided, whatever it decided: a sample of exclusions alone would give the first screening one answer only, and kappa would be 0 or undefined by construction. Its extra cost is the share of the other exclusions that falls in it. The draw ranks a pool's sources by the SHA-256 of `seed|address`, lowest first, with the first eight characters of the run's id as the seed, so anyone can draw it again.

| What | Where it is on file | How it is reported |
|---|---|---|
| Why a source was screened again | `SecondReason` (`included`, `uncertain`, `flagged`) and `AuditSample` on each source in `multivocal-screening.json` | Counted by reason; the targeted agreement as "X of Y agreed", never in kappa |
| The draw | `AuditSeed`, `AuditShare`, `AuditMinimum` in the same file; the rule and the seed in the protocol | The method names the seed and the rule |
| Agreement | `Kappa`, `KappaGrey`, `KappaFormal`, over the audit sample only | Kappa with the sample size, per pool and for both. With one model, kappa measures its stability, not agreement between people. The texts say the screenings ran at temperature 0, or at the model's default temperature when the model took none (`Temperature` in the same file, #1376; the protocol uses `LlmOptions.PlannedTemperature`) |

A disagreement keeps the source and flags it; a failed call, first or second, leaves the source "Error". The method, the protocol, the flow diagram ("Screened: n, of which twice: m"), the funnel on the run view, the abstract's facts, the guidelines table (G10) and the statement on AI use all take their counts from `MultivocalSecondScreening.Count` through `MultivocalScreeningText`. A run screened before this rule has no `AuditSeed` and keeps its old words: every source screened twice, kappa over all of them.

## Flagged decisions

A decision is flagged (`Uncertain`) when the two screenings disagreed, the source's text looked like instructions to the model, the model was unsure, or its call failed. The method (`MultivocalScreeningText.Flagged`) says how many were flagged and why, each counted once by its first reason in that order. It says how many decisions the reviewer looked at and changed, and how many flagged decisions nobody looked at, with the exclusions among them given apart, since an unseen flagged exclusion stands as the model made it. The run metrics count flagged decisions in `UncertainDecisions`, as the systematic review does, and those left unseen in `FlaggedNotLookedAt`, which a systematic line leaves out.

## Seed studies in the formal pool

The formal pool uses the systematic review's seed rule and build-out ([page 3](03-search-and-screening.md#seed-studies)), in `MultivocalScreener.Seeds.cs`. It has no ordinary chaining, so the seed step runs whenever a plan uses the formal pool and the server gives the screener a citation graph and `OpenSources:SeedStudies` above 0 (`Program.cs`).

After the found sources are screened, `ChainFromSeedsAsync` ranks the included academic sources, builds out from the top ones through OpenAlex, and records what they find as formal sources found by "seed chaining: seed N". The duplicate checks are those of the formal search (id, DOI, title, address), and a record not kept goes to `FormalRemoved` under "OpenAlex (seed chaining)". The new sources are screened as one more batch (`ScreenBatchAsync`), with the targeted second screening and an audit sample of their own, and no pilot warning. A seed whose look-up failed is noted on file, and nothing is found from it. A screening started again after a stop finds `SeedChaining` on file and does not build out a second time.

The ledger keeps `SeedChaining` and one `SeedSearches` entry per seed, with its raw answers' files and SHA-256. `PoolCounts.ViaSeeds` counts what the seeds found inside the academic column of the funnel and the academic arm of the flow diagram. `MultivocalFormalText.SeedBlocks` writes the method paragraph and the table of seeds. The protocol (`MultivocalPlanner.SeedStudies`) and the statement on AI use name the step, and the sources list shows each academic source's citation count and whether a seed found it.
