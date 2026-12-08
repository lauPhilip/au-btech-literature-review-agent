---
id: 0009
date: 2026-12-02
status: accepted
area: api
supersedes: none
---

# Bring your own key for the API, MCP and widget

**Decision.** Callers of the API, MCP and widget bring their own model key. There are no partner keys. Only the API and MCP scale across instances; interactive pages stay on one. No completion webhook: polling and MCP Tasks are enough.

**Why.** TraceableAI is a research tool, not a business; it must not pay for others' runs.

**Consequences.** The server's keys are used only by free runs and the developer token (0012).
