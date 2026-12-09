---
id: 0020
date: 2026-12-09
status: accepted
area: models
supersedes: none
---

# Support OpenAI, Gemini and Claude besides Mistral

**Decision.** Reviews can run on OpenAI, Google Gemini and Anthropic's Claude as well as Mistral, and on any OpenAI-compatible server. Mistral stays the default. OpenAI and Gemini go through the OpenAI-format client; Claude gets its own small client, because its OpenAI layer is for testing only and refuses JSON mode. Users will be able to bring a key for any of them; the server's keys for providers other than the default are for developer-token runs only, as in 0019.

**Why.** Lau (9 Dec 2026): the tool should not depend on one model provider, whether open-source, local or commercial.

**Consequences.** A provider is a profile in `Llm/ModelProvider.cs`. Mistral runs and golden files do not change. A provider is offered to users only after a benchmark run on it.
