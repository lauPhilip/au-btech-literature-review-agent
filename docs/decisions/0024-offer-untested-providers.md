---
id: 0024
date: 2026-12-09
status: accepted
area: models
supersedes: none
---

# Offer OpenAI, Gemini and Claude without our own benchmark, labelled as not tested

**Decision.** Visitors, API callers and MCP clients may bring their own key for OpenAI, Google Gemini or Anthropic's Claude as well as Mistral (`Llm:OfferOtherProviders`, on by default). A provider TraceableAI's own benchmark reviews did not run on (`ModelProvider.Tested`: Mistral only) is labelled "Not tested by TraceableAI" in the key dialog, and a run on it says so in its statement on AI use. A local model (an OpenAI-compatible server such as Ollama) is offered only where TraceableAI runs on the user's own machine or in their own Docker install.

**Why.** Lau (9 Dec 2026): the project has no OpenAI, Gemini or Claude keys, so it cannot benchmark them; the aim is to let people use those providers, or a model on their own machine. Readers of a report should still know that the tool's makers never measured it on that model. The hosted server cannot reach a visitor's own computer, and letting it call any address a visitor types would be a security hole.

**Consequences.** This replaces 0020's rule that a provider is offered only after a benchmark run. The server's keys for providers other than its default stay for developer-token runs only (0019, 0020). Mistral runs, their files and the golden files do not change.
