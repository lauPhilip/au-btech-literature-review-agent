# Modules/Systematic

The systematic review, after PRISMA 2020, and its rapid and living variants. `SystematicModule.cs` declares the cards on the start page and the files of its archive. The runs themselves are still done by `PrismaReviewEngine`, whose 32 partial files live in the stage folders (`Pipeline/`, `Search/`, `Screening/`, `Synthesis/`, `Verification/`, `Report/` and `Runs/`). The files that only the systematic review uses move into this folder step by step, as [docs/roadmap/review-modules.md](../../../docs/roadmap/review-modules.md) plans.

| File | What it does |
|---|---|
| `SystematicModule.cs` | The module: its cards, its route and its archive files |
| `RapidProfile.cs` | The rapid review's fixed rules (decision 0021): the input rules the form and engine enforce, and the screening, theme and language settings the next steps read |
| `LivingProfile.cs` | The living review's plan (decision 0029): the cadences, the fixed triggers for a new version, the retirement rule, and the input rules the form and engine enforce |
| `LivingParent.cs` | The previous version's archive as the parent of a living review update: checked (unchanged, listed by this site, a living review) and unpacked into the update's `parent/` folder |
| `LivingChainFile.cs` | `living-chain.json`: every earlier version of a living review with its run id, version, start and manifest SHA-256 |
| `LivingUpdate.cs` | What a living review update did (`LivingUpdateRecord` in the ledger), and the request of an update made from the previous version's ledger |
| `PrismaReviewEngine.LivingStart.cs` | Seeds an update's folder before it starts, from a living run still on the server or an uploaded archive, and refuses a retired review |
| `PrismaReviewEngine.LivingUpdate.cs` | The engine's part of an update: read the previous version, ask the sources from its year, remove records it screened, carry its decisions and studies over, reuse its extractions |
| `SystematicEvidence.cs` | The review's extraction and codebook in the shared shape, for the shared writing steps |
| `SystematicCertainty.cs` | The review's input to the certainty rating of each answer |
| `SystematicSelfCheck.cs` | Gives the finished paper to the self-check (`Report/PaperSelfCheck.cs`) and writes `self-check.json` |

Its pages are still in `Components/Pages/`: the New review page is `Home.razor` and the report page is `SpecMatrix.razor` (see that folder's README). How a systematic review runs is on [wiki page 2](../../../docs/wiki/02-review-pipeline.md).
