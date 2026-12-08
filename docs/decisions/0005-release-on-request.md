---
id: 0005
date: 2026-11-21
status: accepted
area: releases
supersedes: release after every merge
---

# Release only when Lau asks

**Decision.** No release PR and no version tag until Lau asks. Changes collect under `[Unreleased]` in `CHANGELOG.md`.

**Why.** Lau decides when a version is worth publishing and archiving on Zenodo.

**Consequences.** Master is deployed without a release (0011). A release, when asked, follows CONTRIBUTING.md.
