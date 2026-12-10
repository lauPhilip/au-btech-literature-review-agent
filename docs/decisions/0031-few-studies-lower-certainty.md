---
id: 0031
date: 2026-12-10
status: accepted
area: quality
supersedes: none
---

# An answer that rests on three studies or fewer has a serious concern for adequacy of data

**Decision.** The adequacy-of-data domain of the certainty rating is a serious concern when an answer rests on three studies or fewer, and so lowers the rating one level. Before, only an answer resting on one study was lowered. The sensitivity check still asks whether an answer keeps at least two studies.

**Why.** Lau chose this on 10 December 2026 (#1450). In the Kozak run 4cbfe991 an answer resting on three descriptive surveys was rated high certainty, and the discussion repeated "with high certainty". A reader who knows GRADE stops there. Starting lower when no study is experimental was the other option, but it needs each study's design read; this one is a single number in the rule.

**Consequences.** `CertaintyRule.FewSources` is 3 and the methods text states it. Systematic answers (and rapid and living ones, which share the rule) resting on two or three studies drop one level; answers resting on four or more are unchanged.
