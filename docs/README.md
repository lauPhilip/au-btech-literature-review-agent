# docs

The documentation that is not a folder guide. Each code folder of the app has its own README; the map of the code is `ARCHITECTURE.md` at the root, and the rules for working here are in `AGENTS.md`.

| Path | What it is |
|---|---|
| `wiki/` | The developer wiki, copied to the Wiki tab on every merge and served on the site at `/docs`. Start at [wiki/README.md](wiki/README.md) |
| `roadmap/` | The plans: the review modules ([review-modules.md](roadmap/review-modules.md)), the multivocal review's open work ([mlr-todo.md](roadmap/mlr-todo.md)), the rapid review's design ([rapid-review.md](roadmap/rapid-review.md)), the living review's design ([living-review.md](roadmap/living-review.md)), what comes next ([next.md](roadmap/next.md)), the redesign and the history |
| `decisions/` | The decision log: one short file per choice made on purpose, with an index in [decisions/README.md](decisions/README.md) |
| `changelog/` | The notes of older versions, moved out of `CHANGELOG.md` so that it stays under 300 lines |
| `benchmark/` | The published reviews a run is compared with (`tools/Benchmark/`), with their own README |
| `change-map.json` | The "where to make a change" table of `AGENTS.md` as data, checked by `tools/ReleaseCheck/test_change_map.py` |
| `metrics-dictionary.md` | What each column of the Metrics page's downloads means |
| `mutation-testing.md` | The mutation run on the citation check, and what it found |
| `img/` | Pictures and demo recordings for the README and the wiki |

Docs follow the same rules as the code: plain English, short sentences, prose rather than lists, and no file over 300 lines. `DocPathsTests` fails when a page names a file in backticks that does not exist, so a rename must update the docs in the same commit.
