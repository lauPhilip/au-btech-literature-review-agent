# Modules/Multivocal/Paper

The report and the paper of a run, and their references. The report is written in code from the run's files. The paper is written by the shared writing steps from the run's evidence, every citation is checked, and the parts that only this module has are written in code.

| File | What it does |
|---|---|
| `MultivocalReporter.cs` | Writes the report in code, with `.Method.cs` and `.Results.cs` |
| `MultivocalReport.cs` | The report as data, saved as `multivocal-report.md` |
| `MultivocalPools.cs` | The counts of one pool, from the search to the extraction |
| `MultivocalEvidence.cs` | The run's evidence in the shared shape, for the shared writing steps |
| `MultivocalWriter.cs` | Writes the paper and checks every citation, with `.Paper.cs`, `.Answers.cs` and `.Check.cs` |
| `MultivocalPaperFile.cs` | The written paper and its citation audit |
| `MultivocalSelfCheck.cs` | The paper's self-check in code, saved as `self-check.json` |
| `MultivocalPaperParts.cs` | The module's own parts of the paper, in code, with `.Data.cs`, `.Answers.cs` and `.Pools.cs` |
| `MultivocalPaperLatex.cs` | The paper in the shared shape for `main.tex` (class `MultivocalPaper`), with `.Discussion.cs` |
| `MultivocalAppendix.cs` | The paper's appendix tables (sources, quotations, guidelines), for the page and `main.tex` |
| `MultivocalFormalText.cs` | What the paper says about the formal pool, with `.Paper.cs` |
| `MultivocalFrontMatter.cs`, `MultivocalArticleInfo.cs` | The facts the abstract may use, and the front page |
| `GreyReferences.cs` | The references and their BibTeX and RIS files, with `.Formal.cs` for formal sources |
| `GreyProducer.cs` | Who a grey source is credited to |
| `MultivocalReferenceEnrichment.cs` | Completes the formal pool's references from Crossref, OpenAlex and arXiv |

The report and paper pages are in `Pages/`. The paper's files are described on [wiki page 19](../../../../docs/wiki/19-multivocal-run-folder.md).
