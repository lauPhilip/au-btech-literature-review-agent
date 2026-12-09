---
id: 0029
date: 2026-12-09
status: accepted
area: product
supersedes: none
---

# The living review is a chain of versions that the owner updates

**Decision.** The living review is a card on the systematic module. The owner starts each update, on the site or through the API with their own key; the server stores no key and runs no timer. An update starts from the previous version's archive, trusted through a server list of living manifest hashes, and decides only new records. A search with no new include gives a minor version with an update note; new includes give a major version and a new paper. Old decisions are kept when a prompt changes. Quarterly by default; retires on an end date, after three quiet updates, or by hand. No living rapid review for now. Design: [living-review.md](../roadmap/living-review.md).

**Why.** Lau agreed the recommendations on 9 December 2026; they keep bring-your-own-key and 7-day retention, and follow Cochrane and PRISMA-LSR.

**Consequences.** Each version is a whole, verifiable archive; carried-over decisions say which version made them.
