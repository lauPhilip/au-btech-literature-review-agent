---
id: 0001
date: 2026-11
status: accepted
area: models
supersedes: none
---

# Use Mistral Small for screening and checks, Mistral Large for reasoning and writing

**Decision.** Run models are `mistral-small-latest` (the fast model: screening, citation checks) and `mistral-large-latest` (reasoning and writing). Mistral Large 3 is not used.

**Why.** The fast model is far cheaper and good enough for yes/no work; writing needs the large model.

**Consequences.** A new stage picks one of the two by its kind of work. The third screening reading always uses the main model (0013).
