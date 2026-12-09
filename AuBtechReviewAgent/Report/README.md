# Report

Everything a run hands over: the report and its paper, the methods text and the flow diagram written in code, the references, the checklists, the archive and the self-check. Rule 2 of `AGENTS.md` lives here: the method, the counts, the references and the statement on AI use are written by code from what the run did, never by the model. Most files serve every kind of review; the `PrismaReviewEngine.*.cs` parts are the systematic review's own. The tables group the files by job; each file's header says more.

## The systematic report (parts of the engine)

| File | What it does |
|---|---|
| `PrismaReviewEngine.Report.cs` | Fetches the full texts, extracts the studies and numbers the references |
| `PrismaReviewEngine.ReportDraft.cs` | Writes the report in named steps, starting with the outline and first draft |
| `PrismaReviewEngine.CitedSections.cs` | The synthesis and the discussion |
| `PrismaReviewEngine.ReportFrontMatter.cs` | The front matter, the artifact and the closing sections |
| `PrismaReviewEngine.ReportAnswers.cs` | The answer to each research question, and what stands in for missing closing parts |
| `PrismaReviewEngine.ReportCitations.cs` | The citation check, coverage of the included studies, and the report files |
| `PrismaReviewEngine.References.cs` | Fills the gaps in the references before they are numbered |
| `PrismaReviewEngine.Retractions.cs` | Checks the included studies for retractions before their full texts are read |
| `PrismaReviewEngine.ReferenceReality.cs` | Checks each finished reference against its record, right after the enrichment |
| `PrismaReviewEngine.ArtifactLinks.cs` | Puts the checked texts back into the artifact and checks its links |
| `PrismaReviewEngine.Archive.cs` | Fills the shared paper shape for a systematic review and adds the bibliographies |
| `PrismaReviewEngine.ArchiveFigures.cs`, `.ArchiveTables.cs` | The figures and tables of the systematic `main.tex` |
| `PrismaReviewEngine.ArchiveLiving.cs` | A living review's living mode in the methods and its three appendix tables (version history, method compared, PRISMA-LSR) |
| `PrismaReviewEngine.ArchiveWrite.cs` | Writes a systematic run's archive, or its `main.tex` alone |

## Written in code, never by the model

| File | What it writes |
|---|---|
| `MethodsSectionWriter.cs` | PRISMA items 5 to 8, with `.Screening.cs`, `.Studies.cs` and `.NotAssessed.cs` (items 12 to 14) |
| `SearchYieldText.cs` | The methods' sentence on the new records each search string added |
| `PrismaFlowDiagram.cs` | The PRISMA 2020 flow diagram, from the ledger |
| `LivingModeText.cs` | A living review's plan in its protocol (PRISMA-LSR item L1): how often it is searched again, what makes a new version and when it retires (decision 0029) |
| `LivingMethodText.cs` | A living review's methods: the living mode (PRISMA-LSR item L1) and the parts of the method compared with the previous version (item L2), with its appendix table |
| `LivingNoteText.cs` | The short update note of a living review update that found nothing new: what it searched, why there is no new version, and what comes next, including retirement |
| `LivingPaperText.cs` | A living review's version in its paper: the title ending "a living systematic review (version N)", the version strip, "Changes in this version" (PRISMA-LSR item L3) and the version history table (item L4) (#1466) |
| `RapidLimitsText.cs` | A rapid review's search limits in its protocol, method and limitations: the years and their reason, English only, the records per database and no chaining (#1430) |
| `RapidSummaryText.cs` | A rapid brief's five-sentence summary and its scope paragraph, written in code with one checked sentence from the abstract (#1442) |
| `RapidShortcutText.cs` | A rapid brief's method box: the counts and the table of its six shortcuts, what the run did and the likely bias (#1442) |
| `RapidEvidenceTable.cs` | A rapid brief's evidence table, one row per included study from the verified extraction (#1442) |
| `ReadingBasisText.cs` | What the included studies were read from (full text, abstract only, no text), for the front-matter facts and the limitations of the review (#1171, #1183) |
| `SearchStrategyTable.cs` | Every search string as sent to each database (item 7) |
| `SourceCounts.cs` | The records per source (PRISMA-S items 15 and 16) |
| `SeedStudiesTable.cs` | The seed studies of citation chaining |
| `SearchAdequacy.cs` | The guard that marks a too-small search as a pilot |
| `SummaryAgainstExtraction.cs` | Table A.1's summary of a study, checked against its extraction or abstract |
| `InclusionRationaleText.cs` | Table A.1's inclusion rationale in plain words, without code messages |
| `AnswersFromEvidence.cs` | An answer to each question from the verified findings, when the model's failed |
| `CertaintyLatex.cs` | The certainty of the evidence in `main.tex` |
| `AiUseStatement.cs` | The statement on AI use, with `AiUseSteps.cs` and `AiUseOversight.cs` (RAISE 8a to 8e) |
| `AiMarking.cs` | The machine-readable marks that a report is AI-generated |
| `ReferenceEnrichmentText.cs`, `RetractionCheckText.cs`, `ReferenceRealityText.cs` | What the report says about the reference enrichment, the retraction check and the reference check |
| `PaperDeclarations.cs` | The declarations the authors must fill in, as placeholders |

## Checklists

| File | Guideline |
|---|---|
| `PrismaChecklist.cs` | PRISMA 2020, which ends the appendix |
| `PrismaSChecklist.cs` | PRISMA-S, for the search |
| `PrismaLsrChecklist.cs` | PRISMA-LSR, the four items a living review adds; also its extra self-check rows |
| `PrismaRrChecklist.cs` | PRISMA-RR, the six items a rapid brief adds; also its extra self-check rows |
| `SwimChecklist.cs` | SWiM, with `SwimChecklist.Methods.cs` for the methods text |
| `Amstar2Checklist.cs` | AMSTAR 2 and ROBIS, the review's appraisal of itself, with `.Latex.cs` and `.Page.cs` |
| `RaiseChecklist.cs` | RAISE and the 2025 joint position statement on AI in evidence synthesis |

## References

| File | What it does |
|---|---|
| `ApaCitationBuilder.cs` | APA 7 references from the source metadata, with `.Authors.cs`, `.Venue.cs`, `.SentenceCase.cs` (titles) and `.SourceText.cs` (entities and inline TeX); `ReferenceOrder` sorts as APA does |
| `BackgroundReferences.cs` | The earlier reviews the introduction may cite, numbered after the included studies; keeps only the cited ones and gives the methods sentence |
| `ReferenceDetails.cs` | Volume, issue, pages, publisher and arXiv number |
| `JournalRef.cs` | Reads an arXiv journal reference into its parts |
| `JournalRankingMatcher.cs` | The SJR quartile of a venue, from the Scimago files |
| `BibliographyExporter.cs` | BibTeX and RIS files |
| `ReferenceEnricher.cs` | Asks Crossref, OpenAlex or arXiv to fill gaps; `ReferenceAnswers.cs` reads the answers and `ReferenceMerge.cs` fills the record |
| `RetractionCheck.cs` | Checks DOIs for retractions, corrections and expressions of concern |
| `ReferenceRealityCheck.cs` | Compares each reference's title, first author and year with its record at Crossref, OpenAlex or arXiv |
| `CitationMarkers.cs` | Sorts and ranges the in-text citations of `main.tex`, and marks unconfirmed ones |

## The paper and its LaTeX

| File | What it does |
|---|---|
| `ReviewPaper.cs` | The paper of every kind of review in one shape |
| `ReportHeadings.cs` | The systematic paper's headings and captions, shared by main.tex, the report page and the checklists |
| `PaperLatex.cs` | Writes that shape as `main.tex`, with `.Preamble.cs` and `.Escape.cs`; `.Brief.cs` sets a rapid review's one-column brief and `.Note.cs` a quiet living update's short note |
| `LatexText.cs`, `LatexBreaks.cs` | Makes text safe for pdflatex, and lets long words break |
| `TikzDiagram.cs` | Checks a diagram the model wrote before it reaches `main.tex` |
| `ArticleInfo.cs`, `ArticleKeywords.cs`, `AbstractParts.cs` | The front page: facts, keywords and the abstract's parts |
| `ReportEdits.cs` | Puts the reviewer's checked sentence edits into a copy of the report |

## The self-check

`PaperSelfCheck.cs` checks a finished paper in code, without a model call, over one shape (`PaperCheckInput`) that any kind of review can fill. Its checks are split over `PaperSelfCheck.Numbers.cs`, `.Paper.cs`, `.Citations.cs`, `.References.cs`, `.Text.cs`, `.Synthesis.cs`, `.Claims.cs`, `.EarlierReviews.cs`, `.PrismaRr.cs` (a rapid brief's six extra rows) and `.PrismaLsr.cs` (a living review's four). The systematic review fills it in `Modules/Systematic/SystematicSelfCheck.cs`.

## The archive

| File | What it does |
|---|---|
| `RunArchive.cs` | The owner's archive of a run, for every kind of review |
| `RunArchiveCache.cs` | Keeps a finished run's archive, so a repeat download does not build it again |
| `RunManifest.cs` | `manifest.json`: the SHA-256 and size of every file in the archive |
| `DepositArchive.cs` | The archive to share on Zenodo or OSF, with `DepositLicences.cs` for what may be shared |
| `PublicCopy.cs` | The rules every public copy follows, the deposit's and the gallery's |

How the paper is built is on [wiki page 15](../../docs/wiki/15-paper-and-latex.md), the archive on [wiki page 5](../../docs/wiki/05-ledger-and-archive.md), and the report as a whole on [wiki page 4](../../docs/wiki/04-evidence-and-report.md).
