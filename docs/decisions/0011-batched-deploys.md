---
id: 0011
date: 2026-12-08
status: accepted
area: operations
supersedes: none
---

# Deploy in meaningful batches, not after every PR

**Decision.** Merged PRs are not deployed one by one. Run Deploy master (`deploy-manual.yml`) when it matters: before benchmark runs, or after a large batch of fixes.

**Why.** Each deploy costs compute; most single fixes do not need to be live at once.

**Consequences.** Master can be ahead of production. Check what is live before a real run.
