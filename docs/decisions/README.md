# Decisions

This folder is the decision log: the choices about the product, the method and the way of working that the code alone does not explain. Read it before you start work, so you do not undo a choice that was made on purpose. People and AI agents both read it.

Each decision is one short file, `NNNN-slug.md`. It starts with YAML front matter (`id`, `date`, `status`, `area`, `supersedes`), then a title and three short paragraphs: the decision, why in one line, and what follows from it. Status is `accepted` or `superseded by NNNN`. Keep each file under 15 lines and do not justify more than needed.

To add a decision, take the next number, write the file, and add a row below in the same commit. To change one, write a new decision that names the old one in `supersedes`, and set the old one's status to `superseded by` the new number. Never delete a decision. A rule that code or a test already enforces belongs in `AGENTS.md`; this log records why it was chosen.

| Id | Date | Area | Status | Decision |
|---|---|---|---|---|
| [0001](0001-mistral-models.md) | 2026-11 | models | accepted | Use Mistral Small for screening and checks, Mistral Large for reasoning and writing |
| [0002](0002-mistral-global-endpoint.md) | 2026-11-27 | models | accepted | Use Mistral's global endpoint, not the EU one |
| [0003](0003-square-corners.md) | 2026-11-23 | design | accepted | No rounded corners except on buttons |
| [0004](0004-product-focus.md) | 2026-11-23 | product | accepted | Deepen the core review flow, do not widen it |
| [0005](0005-release-on-request.md) | 2026-11-21 | releases | accepted | Release only when Lau asks |
| [0006](0006-csharp-not-rust.md) | 2026-11-23 | code | accepted | Keep hot paths in efficient C#, not Rust |
| [0007](0007-quota-refund.md) | 2026-11-25 | quota | accepted | A failed run is refunded only if it failed before any model call |
| [0008](0008-mysql.md) | 2026-12-02 | data | accepted | Use MySQL for the database |
| [0009](0009-bring-your-own-key.md) | 2026-12-02 | api | accepted | Bring your own key for the API, MCP and widget |
| [0010](0010-benchmark-cap.md) | 2026-12-07 | benchmark | accepted | Cap benchmark runs at 50 records per source |
| [0011](0011-batched-deploys.md) | 2026-12-08 | operations | accepted | Deploy in meaningful batches, not after every PR |
| [0012](0012-developer-token.md) | 2026-12-08 | security | accepted | Sessions reach the live API with the developer token, never with keys |
| [0013](0013-third-reading.md) | 2026-12-08 | screening | accepted | A third reading settles screening disagreements |
| [0014](0014-mmat-cant-tell.md) | 2026-12-08 | quality | accepted | MMAT "can't tell" counts as not met for certainty |
| [0015](0015-no-abstract-to-full-text.md) | 2026-12-08 | screening | accepted | Records with no abstract go to full text, not out |
| [0016](0016-merge-when-green.md) | 2026-12-08 | workflow | accepted | Merge a PR once its checks pass and comments are resolved |
| [0017](0017-claim-issues.md) | 2026-12-08 | workflow | accepted | Parallel sessions claim an issue with a "Working on this" comment |
| [0018](0018-half-abstract-only.md) | 2026-12-08 | quality | accepted | Half of an answer's sources read from the abstract only lowers its certainty |
| [0019](0019-server-source-keys-for-testing.md) | 2026-12-09 | security | accepted | The server's Elsevier and IEEE keys are for test runs only |
| [0020](0020-model-providers.md) | 2026-12-09 | models | accepted | Support OpenAI, Gemini and Claude besides Mistral |
| [0021](0021-rapid-review-design.md) | 2026-12-09 | product | accepted | The rapid review is a fast topic overview in a short brief |
| [0022](0022-slim-answer-store.md) | 2026-12-09 | ledger | accepted | Runs keep a slice of the model's answers, never the prompts |
| [0023](0023-reframe-too-few-studies.md) | 2026-12-09 | screening | accepted | A run with fewer than 3 included studies pauses and offers reframed searches |
| [0024](0024-offer-untested-providers.md) | 2026-12-09 | models | accepted | Offer OpenAI, Gemini and Claude without our own benchmark, labelled as not tested |
| [0025](0025-no-practitioner-summary.md) | 2026-12-09 | report | accepted | The multivocal report has no summary for practitioners |
| [0026](0026-lean-grey-review.md) | 2026-12-09 | product | accepted | The grey literature review is a lean web review through Tavily |
| [0027](0027-mlr-report-structure.md) | 2026-12-09 | report | accepted | The multivocal report keeps Garousi's sections and takes the systematic report's order and look |
| [0028](0028-shared-report-style.md) | 2026-12-09 | design | accepted | Every report shares one style, kept in design/ |
| [0029](0029-living-review-design.md) | 2026-12-09 | product | accepted | The living review is a chain of versions that the owner updates |
| [0030](0030-high-start-at-ninety-percent.md) | 2026-12-09 | quality | accepted | An answer's certainty starts at high when at least 90% of its studies are empirical |
| [0031](0031-few-studies-lower-certainty.md) | 2026-12-10 | quality | accepted | An answer that rests on three studies or fewer has a serious concern for adequacy of data |
