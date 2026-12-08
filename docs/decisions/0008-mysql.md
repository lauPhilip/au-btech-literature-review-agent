---
id: 0008
date: 2026-12-02
status: accepted
area: data
supersedes: PostgreSQL
---

# Use MySQL for the database

**Decision.** The database is MySQL, not PostgreSQL. Stores have a `MySql<Thing>Store` version.

**Why.** The host (Simply) offers MySQL only.

**Consequences.** No PostgreSQL-only features. Runs may be stored, but no user data.
