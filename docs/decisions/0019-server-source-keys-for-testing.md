---
id: 0019
date: 2026-12-09
status: accepted
area: security
supersedes: none
---

# The server's Elsevier and IEEE keys are for test runs only

**Decision.** The server's `ELSEVIER_API_KEY` and `IEEE_API_KEY` are used only by runs with the developer token: an API call with `X-Dev-Token` and no Mistral key, or the form with a valid developer access token (`UserApiKeys.ServerSourceKeys`). Every other visitor searches Scopus and IEEE Xplore only with keys they entered themselves; without one, that database is skipped and named as unavailable.

**Why.** The maintainer's licence must not be shared with the public, but benchmark runs need Scopus and IEEE Xplore to measure recall fairly.

**Consequences.** Another module's search on the server's keys (the multivocal formal pool, `CreateServerSource`) gets no Scopus or IEEE Xplore either. The flag is never stored with a visitor's keys.
