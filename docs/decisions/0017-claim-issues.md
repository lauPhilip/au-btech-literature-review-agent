---
id: 0017
date: 2026-12-08
status: accepted
area: workflow
supersedes: none
---

# Parallel sessions claim an issue with a "Working on this" comment

**Decision.** Before starting an issue, a session comments "Working on this" on it, and skips issues that already have such a comment or an open or recently merged PR that names them.

**Why.** Several sessions work on issues at once and must not do the same work twice.

**Consequences.** Check comments and PRs before starting, not only labels.
