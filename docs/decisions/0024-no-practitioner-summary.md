---
id: 0024
date: 2026-12-09
status: accepted
area: report
supersedes: none
---

# The multivocal report has no summary for practitioners

**Decision.** The multivocal review writes no separate "Summary for practitioners" section. Its report closes like the systematic one: the implications for practitioners and researchers sit in the discussion, then the conclusion and the declarations. Its sections follow the reporting phase of Garousi et al. (2019), and it should look and feel like the systematic report.

**Why.** Lau, 9 December 2026: a multivocal review is a report like the systematic one, and a checklist for practitioners on top of the implications did not make sense.

**Consequences.** The writing step, its prompt and checks (`WritePractitionerSummaryAsync`, `SourceCount`) are gone, so a run makes one model call fewer. Papers written before keep their summary in `mlr-paper.json`, but the page and main.tex no longer show it. The stage name `practitioner-summary` stays known so older runs' model calls are still grouped.
