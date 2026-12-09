---
id: 0022
date: 2026-12-09
status: accepted
area: ledger
supersedes: none
---

# Runs keep a slice of the model's answers, never the prompts

**Decision.** Every run keeps the text of the model answers the code rejected, with the problem that was sent back, in `llm-answers.json.gz`. A run with the developer token (`UserApiKeys.ServerSourceKeys`, which is how the benchmarks run) also keeps every answer, keyed by its prompt's SHA-256. Prompts are never kept. The file is in the owner's archive, and left out of the archive to share and the gallery copy.

**Why.** A full store of prompts and answers would add about 1.2 MB, zipped, to each run (measured on the Razaq benchmark run eba2ba51: 5.1 MB of prompts and 0.7 MB of answers over 654 calls). Prompts are built again in code from inputs the archive already holds, so the ledger's prompt fingerprint is enough to find an answer. The rejected answers explain most faults (#1358) and cost about 10 KB a run. Keeping every answer, about 180 KB a run, is only worth it for the benchmark runs that become replay fixtures (#627).

**Consequences.** Ordinary runs grow by a few kilobytes at most. A benchmark run can be replayed from its archive without asking the model again. The multivocal review writes the file too (#1367). It has no developer token, and its runs are made on a developer's own machine, so a multivocal run on a server in Development keeps every answer as well; elsewhere it keeps the rejected ones. Answers quote the papers' text, so the file follows the same sharing rules as `llm-calls.json`.
