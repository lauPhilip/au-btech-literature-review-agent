---
id: 0023
date: 2026-12-09
status: accepted
area: screening
supersedes: none
---

# A run with fewer than 3 included studies pauses and offers reframed searches

**Decision.** When screening leaves fewer than 3 included studies, a run started from the web form pauses before full texts and writing, and offers 3 to 5 reframed search phrases with their match counts per database. The person goes on or stops to search again. The pause after screening comes first; hit counts before a run (#1385) follow.

**Why.** A business topic found many records but none that fit, because the field uses other words; the run wrote an empty review. Lau chose the pause after screening on 9 December 2026, because counts before the run would not have caught it.

**Consequences.** Suggestions are model output checked in code and counted by the databases, all in `reframe.json`. A run that does not ask for the pause (the default for the API) is unchanged.
