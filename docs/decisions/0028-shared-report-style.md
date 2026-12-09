---
id: 0028
date: 2026-12-09
status: accepted
area: design
supersedes: none
---

# Every report shares one style, kept in design/

**Decision.** All reports (systematic, multivocal, rapid brief, later living) share the systematic report's look: one front page, serif to read and sans to use, navy as the only brand colour, square parts, journal table and figure rules, sentence case. Each keeps its own guideline's sections. One output-page shell serves them all. The style lives in `design/` (README and tokens.json).

**Why.** Lau wants every report TraceableAI produces to feel the same; agreed on the canvas on 9 December 2026.

**Consequences.** A change of colour, font or part is made in `design/` and in the files it names, in one pull request. Differences found then are issues #1419, #1420 and #1421.
