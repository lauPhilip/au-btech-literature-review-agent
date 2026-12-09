# The rapid review: design

The rapid review is a fast overview of a topic, delivered as a short brief rather than a full paper. It cuts breadth and length, never checks. It searches fewer sources, screens most records once with a measured audit sample, and writes two to four pages: at most three findings with their citations, an evidence table, the gaps, and a box that states every shortcut. Every quote check, citation check, MMAT appraisal and certainty rating stays as it is in the systematic review.

It is the "rapid" card on the systematic module, not a new module, as [review-modules.md](review-modules.md) plans. Lau agreed the design on 9 December 2026 ([decision 0021](../decisions/0021-rapid-review-design.md)). Steps R2 and R3 are built: the card can be previewed in Development, its input rules hold, and a rapid run screens with the targeted second screening and its kappa fallback. The first part of R5 is built: a rapid run keeps at most three themes, writes no discussion, answers or closing parts, and its `main.tex` ends with a section on the gaps written in code. R4 is built: a rapid run reads each record's language from its source's metadata, removes records in another language before screening and counts them in the flow diagram, and the reviewer gives a one-line reason for the year range. The protocol, the method and the limitations state every search limit in code. The brief's own layout (the five-sentence summary, the shortcut box and the evidence table) waits for the shared report style that is being designed for every review. The order of work is in the last section. The card stays hidden in production until a real run has been read and its faults fixed.

## What the guidance asks

The Cochrane Rapid Reviews Methods Group's 2024 update ([Garritty et al., BMJ 384:e076335](https://doi.org/10.1136/bmj-2023-076335)) gives 24 recommendations. Its interim reporting guidance ([Stevens et al., BMJ Evidence-Based Medicine, 2024](https://eprints.whiterose.ac.uk/id/eprint/215902/)) adds six rapid-review items on top of PRISMA 2020. Both are written for teams of people, where a shortcut saves a person's hours. In TraceableAI the second reviewer is a second model call, so the table maps each recommendation to what it means here.

| Cochrane recommendation | What it means in TraceableAI | In the rapid review |
|---|---|---|
| R1 Involve knowledge users | Ask who the overview is for; report it (PRISMA-RR item 3) | A short field on the form, kept as data |
| R2 Protocol, made public | `protocol.md` with its hash, before the search | As in the systematic review |
| R3.1–3.2 Limit questions and outcomes | One topic; research questions optional, at most two; at most seven extraction fields | Enforced by the input check |
| R3.3–3.5 Date and language limits, justified | A year range with a one-line reason in the protocol; English only | Enforced |
| R3.6, R13 Systematic reviews first | Not followed on purpose: the rapid review is a fresh starting point for a topic | Existing reviews are screened and appraised like any study |
| R5 At least two databases | The form refuses fewer than two sources | Enforced |
| R7 Limit supplementary searches | No citation chaining, no most-cited seeds | Off |
| R8–R9 Dual-screen at least 20%, single-screen if kappa is 0.8 or more | Targeted second screening with an audit sample, and full dual screening if kappa falls below 0.8 | See below |
| R10–R12 Key fields; one extracts, a second verifies | Every value already needs a verbatim quote found in the source | As in the systematic review |
| R14–R16 Never skip risk of bias | MMAT, and AMSTAR 2 for included reviews | As in the systematic review |
| R17–R18 Describe the studies, then a narrative synthesis | An evidence table, then at most three themes | Shorter |
| R21–R23 Certainty of the main findings | The certainty rating per finding | As in the systematic review |
| R24 Report the restricted methods and their biases | A box and a limitations paragraph written in code | New |

The joint AI position statement of Cochrane, Campbell, JBI and CEE ([Flemyng et al., 2025](https://pmc.ncbi.nlm.nih.gov/articles/PMC12594113/)) notes that single-reviewer abstract screening misses about 13% of relevant studies, and that an AI second screener can reduce that loss. The audit sample measures exactly this, and the brief reports it.

## Shortcuts, and what is never cut

The card fixes six shortcuts in code. A reviewer cannot switch them off on the rapid card; someone who wants them off runs a systematic review. Fixing them keeps rapid runs comparable and keeps the limitations honest, because code knows exactly which shortcuts ran.

| Shortcut | Rule in code | Likely bias, as the brief states it |
|---|---|---|
| Narrow scope | One topic; research questions optional, at most two; at most seven extraction fields | Outcomes outside the scope are not reported |
| Time limit | A year range is required, with a reason kept in the protocol | Older studies are missed |
| English only | Records whose metadata names another language are removed and counted | Language bias |
| Fewer records | At least two databases, at most 50 records per source | Studies indexed only elsewhere, or ranked lower, are missed |
| No citation chaining or seeds | Snowballing and most-cited seeds are off | Studies found only through references are missed |
| Targeted second screening | A second screening for every include, every unsure decision, every record with flagged text and a 20% audit sample; every record is screened twice if the audit's kappa is below 0.8 | Some relevant records may be excluded on one reading; the audit kappa measures how often |

What is never cut is what makes TraceableAI trustworthy. Every extracted value still needs a verbatim quote found in the source, and every citation is still checked and repaired. MMAT appraisal and the certainty rating still run. The third reading still settles disagreements ([0013](../decisions/0013-third-reading.md)), records without an abstract still go to full text ([0015](../decisions/0015-no-abstract-to-full-text.md)), and the abstract-only rule for certainty still holds ([0018](../decisions/0018-half-abstract-only.md)). The methods text, the counts and the flow diagram are still written in code.

The kappa fallback is the one adaptive rule. It is written into the protocol before the search, so it is the kind of planned decision point that PRISMA-RR item 1 asks a review to report, and the brief says whether it fired.

## The output: a short brief

A rapid run ends in a brief of two to four pages. It uses the shared paper builder (`ReviewPaper.cs`) and the paper page, with fewer sections, and it is downloaded as `main.tex` and PDF in the archive like any run.

| Part of the brief | Length | Written by |
|---|---|---|
| Title and a five-sentence summary | Half a page | The front-matter writer, with numbers from code |
| Scope: the topic, who it is for, the limits | A short paragraph | Code |
| "How this overview was made": sources, counts, the shortcut table, the audit kappa | A box and a small flow diagram | Code |
| Findings: at most three, each a short cited paragraph with its certainty | One to two pages | The theme writer, the citation check and repair, the certainty rule |
| Evidence table: one row per included study (design, setting, main finding, MMAT) | One table | Code, from the verified extraction |
| Gaps: what the evidence does not cover | A short paragraph | Code lists the thin areas; the model writes one checked paragraph |
| Limitations | A short paragraph | Code |
| References | As needed | Code |

The writing stages that make a systematic paper long are dropped; the ones that keep it honest stay.

| Writing stage of the systematic review | In the rapid review |
|---|---|
| Outline, theme sections, coverage fill, repeat check | Kept, with at most three themes of about 150 words each |
| Discussion and answers to the research questions | Dropped; each finding speaks for itself |
| Automated peer review and revision | Kept, one pass: a short text is cheap to review and each error weighs more |
| Closing: implications, future research, conclusion | Dropped; the gaps paragraph replaces it |
| Concept map or table artifact | Kept, optional |
| Citation check, repair and sense check | Kept, unchanged |

The self-check (`SystematicSelfCheck.cs`) gets the six PRISMA-RR items as extra rows for rapid runs, so a missing item shows on the paper page like any other fault. Built in #1443: the rows and an appendix table come from `Report/PrismaRrChecklist.cs`; item 3 stays a note. Since #1460 the form asks, optionally, who the overview is for (R1): the answer goes into the protocol and the scope, and item 3 is then reported in part.

## Shared code

A rapid run is a `ReviewRequest` with the method "rapid", run by `PrismaReviewEngine` as today. One new class, a rapid profile in `Modules/Systematic/`, turns the method into the fixed settings above, and the engine asks it at the few points where the paths split. There is no second engine.

| Part | Reused as it is | Changed or new | Effect on the systematic review |
|---|---|---|---|
| Card | The "rapid" card in `SystematicModule.cs` | Its description and feature list | None |
| Settings | `ReviewRequest`, `ReviewInputGuard.cs` | The rapid profile; the input check enforces the rapid rules | None |
| Language | — | Records get a language from the source's metadata where it has one; records with none are kept and counted | The field is filled but not used |
| Second screening | The rule in `TargetedSecondScreening.cs` (moved from the multivocal module) | Moved to `Screening/` as a shared step, with the kappa fallback | None; the multivocal review keeps its behaviour and golden files |
| Third reading, extraction, MMAT, grounding, certainty | All of it | Nothing | None |
| Writing | `ReviewWriter`, `ThematicSynthesis` | A theme cap and the skipped stages, read from the profile | None |
| Paper | `ReviewPaper.cs`, `MethodsSectionWriter`, `PrismaFlowDiagram.cs` | The brief's sections, the shortcut box, two flow-diagram boxes | The systematic `main.tex` golden file must not change, and a test shows it |
| Preview | `ReviewModulesOptions.cs` | Preview by card key as well as module key, because the systematic module is already live | None; production lists nothing |
| Tests | The module kit | A full fake rapid run through the kit, and a golden `rapid-main.tex` | None |

## Order of work

Each step is one pull request that leaves the systematic review unchanged and the rapid card hidden in production.

| Step | Pull request | Main files |
|---|---|---|
| R1 | This design and its decision | `docs/roadmap/`, `docs/decisions/` |
| R2 | Preview by card key, the rapid profile and the input rules; the `appsettings.Development.json` line is shown to Lau before it is written | `Pipeline/`, `Modules/Systematic/` |
| R3 | The targeted second screening as a shared step, then used for rapid runs with the kappa fallback | `Screening/`, `Modules/Multivocal/Screening/` |
| R4 | Search limits: language from metadata, the language and year counts in the ledger and the flow diagram, no chaining or seeds | `Sources/`, `Search/`, `Report/` |
| R5 | The brief: its sections, the skipped writing stages, the shortcut box, the PRISMA-RR self-check rows, a golden `rapid-main.tex` and a wiki page | `Synthesis/`, `Report/`, `docs/wiki/` |

Then one real rapid run on a benchmark topic, a read of its `main.tex` and paper page, and an issue for each fault a reader would notice, before the card's `Available` flag is switched on.
