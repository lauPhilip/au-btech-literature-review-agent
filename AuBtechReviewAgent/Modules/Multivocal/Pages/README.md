# Modules/Multivocal/Pages

The pages of the multivocal review. They get their usings from `Modules/_Imports.razor`, and a Razor component takes its namespace from this folder (`AuBtechReviewAgent.Modules.Multivocal.Pages`), so a code-behind here declares it too.

| Address | File | What the page is |
|---|---|---|
| `/mlr`, `/mlr/{RunId}` | `MultivocalStart.razor` | The planning form, then the planned run with its tabs |
| `/mlr-report/{RunId}` | `MultivocalReportPage.razor` | The report of a synthesised run, written in code from its files |
| `/mlr-paper/{RunId}` | `MultivocalPaperPage.razor` | The paper of a checked run, with its citations |
| `/web-review`, `/web-review/{RunId}` | `WebReviewPage.razor` | The one-screen form of the lean grey literature review (decision 0026), and a planned run as it searches, screens and reads its pages (`WebReviewPageRun.razor`), with its protocol; Development only while it is built. Its state is in `WebReviewPage.razor.cs` |
| `/web-report/{RunId}` | `WebReportPage.razor` | The short report of a web review on the shared output page (`ReportShell`): summary, method written in code, one section per theme, the sources with their kind and read date, and the references; every citation opens what the check found. Its state is in `WebReportPage.razor.cs`; Development only while it is built |

## Parts of the planning and run page

`MultivocalStart.razor.cs` holds the page's state, `MultivocalStart.Planning.cs` the planning form's logic and `MultivocalStart.Sources.cs` what the Sources found tab shows, and `MultivocalStart.Rerun.cs` running a review again from a step (development only). `MultivocalStartPart.cs` is the base of the parts below that read and change the page's state.

| File | What it shows |
|---|---|
| `MultivocalNeedStep.razor` | Steps 1 and 2 of the plan: what the review is for, and the questions of the guidelines |
| `MultivocalQuestionsStep.razor` | Step 3: the research questions |
| `MultivocalSearchStep.razor` | Step 4: the kinds of grey literature, where to search them and the search strings |
| `MultivocalPreviewTab.razor` | What the review will do with the current answers |
| `MultivocalRunHeader.razor` | The head of a planned run |
| `MultivocalRunSettings.razor` | The run's stage, plan, address and protocol |
| `MultivocalProgressTab.razor`, `MultivocalProgressPanel.razor` | The progress of the run |
| `MultivocalRerunPanel.razor` | Development only: run the review again from a step, on a copy |
| `MultivocalPoolFunnel.razor` | The grey and the academic pool side by side |
| `MultivocalSourcesTab.razor` | Every search with its hits, and every source found |
| `MultivocalSourceQuality.razor`, `MultivocalSourceExtraction.razor` | A source's quality score and its extraction |
| `MultivocalMapTab.razor` | The systematic map's versions and attributes |
| `MultivocalThemesTab.razor` | The themes of each research question |

`MultivocalPaperClosing.razor` is the paper page's sections after the results, and `MultivocalPaperAppendix.razor` its appendix after the references. The pages are described on [wiki page 6](../../../../docs/wiki/06-web-app-and-operations.md), under "The grey literature review's pages".
