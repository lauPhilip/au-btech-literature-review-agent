# tools

The tools around the app: the checks that CI runs, the test scope, and the command-line tools for measuring the review against people. None of it is part of the running site.

| Path | What it is | Read more |
|---|---|---|
| `test-scope.sh` | Maps the files a branch changed to the tests they can affect, and runs them with `--run`; `test-scope.ps1` is the same for Windows | [wiki page 7](../docs/wiki/07-extending-and-testing.md) |
| `ReleaseCheck/` | The checks of a release (tag, `CHANGELOG.md`, `CITATION.cff`, the release notes' style), the change map and the workflows, in Python with the standard library only | `ReleaseCheck/README.md` |
| `a11y/` | The browser checks of the accessibility job: axe-core, the smoke test, the print and paged-report checks, the calls-to-action check, the laptop-fit check, the embed check and the demo recordings | [wiki page 13](../docs/wiki/13-accessibility.md) |
| `ScreeningEval/` | A command-line tool that runs the screening prompt over a dataset with human decisions and reports recall, precision and Cohen's kappa | [wiki page 3](../docs/wiki/03-search-and-screening.md) |
| `Benchmark/` | Compares a run with a published systematic review from the benchmark set in `docs/benchmark/` | `Benchmark/README.md` |

The Python checks run with `python3 -m unittest discover -s tools/ReleaseCheck` (and `-s tools/Benchmark`). The browser checks need the app running and `npm ci` in `tools/a11y/`; `a11y/run-checks.sh` runs them side by side as CI does. `ScreeningEval/` needs a model key, so it never runs in CI.
