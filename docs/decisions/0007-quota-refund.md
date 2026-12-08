---
id: 0007
date: 2026-11-25
status: accepted
area: quota
supersedes: none
---

# A failed run is refunded only if it failed before any model call

**Decision.** A free run that fails is given back only when no model call was made. Failures after a model call stay counted, even if the site caused them.

**Why.** A run made to fail late must not be repeatable for free.

**Consequences.** `RunQuotaService` refunds from the call count in the run's ledger. Owner cancellations have their own once-a-day refund.
