# Modules/Multivocal

The multivocal literature review, after the guidelines of Garousi, Felderer and Mäntylä (2019), and the grey literature review as its variant with only the grey pool. `MultivocalModule.cs` declares both cards on the start page: the grey literature card can be run, and the multivocal card still says "coming soon". The planning form is at `/mlr`, the report at `/mlr-report/{RunId}` and the paper at `/mlr-paper/{RunId}`.

A run goes through the same steps as the guidelines' phases, and the code is split into one folder per step, in the order of a run. `Run/MultivocalRunner.cs` runs a planned review from step to step on the server. Each step reads the files of the steps before it and writes its own file to the run folder, which `MultivocalModule.ArchiveFiles` puts in the archive. Each file is named after the class it holds, so a search for a class finds its file: `MultivocalScreener.cs` declares `MultivocalScreener`, `MultivocalReporter.cs` declares `MultivocalReporter`, and `MultivocalReport.cs` declares the type `MultivocalReport`. The `...File.cs` files hold the shape of a file in the run folder.

The folders only sort the files. Every C# file still declares the namespace `AuBtechReviewAgent`, so moving a C# file between them changes nothing in the code. The Razor pages stay in `Pages/`, because a Razor component takes its namespace from its folder.

| Folder | What it holds | README |
|---|---|---|
| `Plan/` | The plan, its checks and the protocol, and the start of a run | [Plan/README.md](Plan/README.md) |
| `Search/` | The grey and formal searches, and the pages kept of the found sources | [Search/README.md](Search/README.md) |
| `GreySources/` | The free grey literature searches and the Tavily web search, behind `IGreySource` | [GreySources/README.md](GreySources/README.md) |
| `Web/` | The lean grey literature review through Tavily (decision 0026), being built | [Web/README.md](Web/README.md) |
| `WebPages/` | Fetching a page politely and keeping its readable text | [WebPages/README.md](WebPages/README.md) |
| `Screening/` | The screening against the plan's criteria, and the second screening | [Screening/README.md](Screening/README.md) |
| `Quality/` | The quality checklist and its scores, and what the model is given of a long page | [Quality/README.md](Quality/README.md) |
| `Extraction/` | The systematic map and the extraction against it | [Extraction/README.md](Extraction/README.md) |
| `Synthesis/` | The themes of each research question | [Synthesis/README.md](Synthesis/README.md) |
| `Paper/` | The report, the paper, the references and the pool counts | [Paper/README.md](Paper/README.md) |
| `Run/` | The runner, the progress, the live line and the call log | [Run/README.md](Run/README.md) |
| `Pages/` | The planning form, the run view, the report page and the paper page | [Pages/README.md](Pages/README.md) |

The tests are in `AuBtechReviewAgent.Tests/Modules/Multivocal/`, one folder beside the module kit. A change in any folder here runs them all (`tools/test-scope.sh`). The run folder is described on [wiki page 19](../../../docs/wiki/19-multivocal-run-folder.md), the screening on [wiki page 20](../../../docs/wiki/20-multivocal-screening.md), and the plan and its open work in [docs/roadmap/mlr-todo.md](../../../docs/roadmap/mlr-todo.md).
