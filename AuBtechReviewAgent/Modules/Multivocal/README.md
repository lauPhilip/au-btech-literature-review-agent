# Modules/Multivocal

The multivocal literature review, after the guidelines of Garousi, Felderer and Mäntylä (2019), and the grey literature review as its variant with only the grey pool. `MultivocalModule.cs` declares both cards on the start page: the grey literature card can be run, and the multivocal card still says "coming soon". The planning form is at `/mlr`, the report at `/mlr-report/{RunId}` and the paper at `/mlr-paper/{RunId}`.

A run goes through the same steps as the guidelines' phases, and the tables below follow it. `MultivocalRunner.cs` runs a planned review from step to step on the server. Each step reads the files of the steps before it and writes its own file to the run folder, which `MultivocalModule.ArchiveFiles` puts in the archive. Each file is named after the class it holds, so a search for a class finds its file: `MultivocalScreener.cs` declares `MultivocalScreener`, `MultivocalReporter.cs` declares `MultivocalReporter`, and `MultivocalReport.cs` declares the type `MultivocalReport`. The `...File.cs` files hold the shape of a file in the run folder.

## Plan

| File | What it does |
|---|---|
| `MultivocalPlan.cs` | The planning answers, in the order of the guidelines |
| `MultivocalGuidelines.cs` | The fixed parts of the guidelines that the planning form asks about |
| `MultivocalPlanGuard.cs` | Looks for text in the plan that reads like instructions to the model |
| `MultivocalCriteriaCheck.cs` | Warns when the selection criteria look too broad |
| `MultivocalProtocol.cs` | Writes the protocol from the plan, in code |
| `MultivocalPlanner.cs` | Starts a run from a complete plan and keeps `multivocal-plan.json` |

## Search and pages

| File | What it does |
|---|---|
| `MultivocalSearcher.cs` | Runs the grey searches with the plan's strings and stopping rule, and writes `multivocal-ledger.json` |
| `MultivocalSearcher.Formal.cs` | The formal pool's search in the academic databases |
| `GreySources/` | The free grey literature searches, behind `IGreySource` (own README) |
| `MultivocalPages.cs` | Keeps the text of each found source's page, through `WebPages/` (own README) |
| `MultivocalPages.StackExchange.cs` | Keeps a Stack Exchange question from the API, since the site refuses page requests |
| `MultivocalPages.Formal.cs` | Keeps a formal source's open full text |

## Screening

| File | What it does |
|---|---|
| `MultivocalScreener.cs` | Screens the sources with the plan's criteria, with `.Source.cs` and `.Seeds.cs` |
| `MultivocalSecondScreening.cs` | Says which sources are screened a second time |
| `MultivocalPilotCheck.cs` | Warns when the first sources of a pool are included too often |
| `MultivocalScreeningFile.cs` | The shape of the screening file |
| `MultivocalScreeningText.cs` | What the method, the paper and the run view say about the screening, in code |

## Quality

| File | What it does |
|---|---|
| `GreyQualityChecklist.cs` | Table 7 of the guidelines: 20 items in eight criteria |
| `MultivocalQualityAssessor.cs` | Scores the included grey sources, with `.Fetch.cs`, `.Answers.cs` and `.Formal.cs` |
| `MultivocalQualityFile.cs` | The shape of the quality file |
| `GreyPageText.cs`, `FormalExtractionText.cs`, `PassageSelection.cs` | What the model is given of a long page or full text |

## Map, extraction and synthesis

| File | What it does |
|---|---|
| `MultivocalMapper.cs` | Builds the systematic map, with `.Rules.cs`; `MultivocalMapFile.cs` is its file |
| `MultivocalExtractor.cs` | Extracts every source against the fixed map, with `.Prompt.cs`; `MultivocalExtractionFile.cs` is its file |
| `OpenNameMerger.cs`, `ToolNameRules.cs` | One countable name per thing in the open attributes |
| `MultivocalSynthesiser.cs` | Groups each question's findings into themes, with `.Ask.cs`, `.Support.cs` and `.Themes.cs`; `MultivocalSynthesisFile.cs` is its file |
| `MultivocalRelationship.cs` | Answers a relationship question in code |
| `MultivocalPools.cs` | The counts of one pool, from the search to the extraction |

## Report and paper

| File | What it does |
|---|---|
| `MultivocalReporter.cs` | Writes the report in code, with `.Method.cs` and `.Results.cs` |
| `MultivocalReport.cs` | The report as data, saved as `multivocal-report.md` |
| `MultivocalEvidence.cs` | The run's evidence in the shared shape, for the shared writing steps |
| `MultivocalWriter.cs` | Writes the paper and checks every citation, with `.Paper.cs`, `.Answers.cs` and `.Check.cs` |
| `MultivocalPaperFile.cs` | The written paper and its citation audit |
| `MultivocalPaperParts.cs` | The module's own parts of the paper, in code, with `.Data.cs`, `.Answers.cs` and `.Pools.cs` |
| `MultivocalPaperLatex.cs` | The paper in the shared shape for `main.tex` (class `MultivocalPaper`), with `.Discussion.cs` |
| `MultivocalFormalText.cs` | What the paper says about the formal pool, with `.Paper.cs` |
| `MultivocalFrontMatter.cs`, `MultivocalArticleInfo.cs` | The facts the abstract may use, and the front page |
| `GreyReferences.cs` | The references and their BibTeX and RIS files, with `.Formal.cs` for formal sources |
| `GreyProducer.cs` | Who a grey source is credited to |
| `MultivocalReferenceEnrichment.cs` | Completes the formal pool's references from Crossref, OpenAlex and arXiv |

## The run

| File | What it does |
|---|---|
| `MultivocalRunner.cs` | Runs the steps one after another, with `.Queue.cs`, `.Cancel.cs`, `.Key.cs` and `.References.cs` |
| `MultivocalProgress.cs` | The steps as the progress panel shows them |
| `MultivocalLiveActivity.cs` | The live line of a running review |
| `MultivocalRunLog.cs` | The call log and the metrics |

The pages are in `Pages/`, with its own README. The tests are in `AuBtechReviewAgent.Tests/Modules/Multivocal/`, one folder beside the module kit. The run folder is described on [wiki page 19](../../../docs/wiki/19-multivocal-run-folder.md), the screening on [wiki page 20](../../../docs/wiki/20-multivocal-screening.md), and the plan and its open work in [docs/roadmap/mlr-todo.md](../../../docs/roadmap/mlr-todo.md).
