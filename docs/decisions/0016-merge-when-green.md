---
id: 0016
date: 2026-12-08
status: accepted
area: workflow
supersedes: none
---

# Merge a PR once its checks pass and comments are resolved

**Decision.** Claude merges its own PR into master when every check passes and every review comment and CodeQL alert is fixed and resolved. No wait for a human approval.

**Why.** Work should not stall while Lau is away.

**Consequences.** Fix failing checks instead of leaving a PR open. Use the REST merge call; `mergeable_state` can say blocked while checks are green.
