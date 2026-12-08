---
id: 0003
date: 2026-11-23
status: accepted
area: design
supersedes: redesign choice of 16 px cards and 10 px inputs
---

# No rounded corners except on buttons

**Decision.** Only buttons have a radius (`rounded-btn`, 10 px). Cards, panels, fields, chips, badges and table cells are square. Truly round shapes (dots, spinners, pie charts) use `rounded-full`.

**Why.** A plain, academic look; the rounded redesign was tried and reverted.

**Consequences.** Shared `ui-*` classes carry the rule. Do not add `rounded-*` classes to anything but buttons.
