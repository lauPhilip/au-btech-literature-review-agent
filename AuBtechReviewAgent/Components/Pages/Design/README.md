# Components/Pages/Design

Pages that exist only in development. Each shows a real page or part of the site with made-up content, so the design can be checked in a browser and the accessibility job in CI (`tools/a11y/`) can test the page in every state. In production each of them answers "not found".

| Address | File | What it shows |
|---|---|---|
| `/design/frame` | `FramePreview.razor` | The app frame (`AppLayout`) with content long enough to scroll |
| `/design/run` | `RunPreview.razor` | The New review page while a run is going, when it stopped and when it is done |
| `/design/mlr-run` | `MultivocalRunPreview.razor` | The head and progress panel of a running multivocal review |
| `/design/report` | `ReportPreview.razor` | The report page of a systematic review, with a made-up finished run |
| `/design/metrics` | `MetricsPreview.razor` | The Metrics page with made-up runs instead of the store |

Two files hold the made-up data. `SampleReport.cs` writes a finished systematic review to a run folder (its ledger, report, citation audit and protocol) for `/design/report`, and `SampleMetrics.cs` gives the Metrics preview enough runs to fill its chart and tables. The Razor pages take the namespace `AuBtechReviewAgent.Components.Pages.Design` from this folder; the two C# files keep the app's single namespace. How the accessibility job uses these pages is on [wiki page 7](../../../../docs/wiki/07-extending-and-testing.md).
