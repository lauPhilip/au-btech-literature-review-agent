---
id: 0012
date: 2026-12-08
status: accepted
area: security
supersedes: none
---

# Sessions reach the live API with the developer token, never with keys

**Decision.** A request may carry `X-Dev-Token`. When it matches `Quota:AdminToken`, the run uses the server's Mistral, Elsevier and IEEE keys. Claude sessions get the header from the cloud environment's network secret; no key or token is pasted into a session or the repository. (PR #1209, PR #1220)

**Why.** Benchmarks and checks need real runs without spreading secrets.

**Consequences.** A wrong or blank token gets the same 401 as no key. The token is never logged or written to a run file.
