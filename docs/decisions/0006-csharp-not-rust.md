---
id: 0006
date: 2026-11-23
status: accepted
area: code
supersedes: none
---

# Keep hot paths in efficient C#, not Rust

**Decision.** Slow functions are made faster in C#. No part is rewritten in Rust.

**Why.** One language keeps the build, tests and contributors simple; the gain from Rust was small.

**Consequences.** Profile and optimise in .NET first.
