---
id: 0025
date: 2026-12-09
status: accepted
area: product
supersedes: none
---

# The grey literature review is a lean web review through Tavily

**Decision.** The Grey Literature Review card becomes a lean web review: one planning screen, a web search through the Tavily API, one screening, page snapshots, findings with checked quotes, themes and a short report whose citations are checked. It drops Garousi's G-prompts, the second screening, the Table 7 quality score, the systematic map, the practitioner summary, the peer review and the LaTeX paper. Garousi's full method stays on the Multivocal Literature Review card. The plan is [docs/roadmap/grey-review.md](../roadmap/grey-review.md).

**Why.** Lau found the grey card too close to the full multivocal review, when it is meant to search the internet and review what it finds. He chose the lean Tavily review on 9 December 2026 over keeping the free sources beside it or slimming only the form.

**Consequences.** Tavily's terms forbid storing its output, so a run keeps only the addresses of its hits, the search strings and when they ran, never Tavily's answer; Lau chose this over another search engine on 9 December 2026. The server needs a Tavily key in its configuration (`Tavily:ApiKey`). Every rule of AGENTS.md still holds. Runs planned before the change keep their plan and pages. Both cards stay in the multivocal module, and a plan names the recipe it runs.
