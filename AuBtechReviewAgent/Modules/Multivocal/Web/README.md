# Modules/Multivocal/Web

The lean grey literature review: a web review through the Tavily search API, which the Grey Literature Review card will run once it is finished (decision [0026](../../../../docs/decisions/0026-lean-grey-review.md), plan in [docs/roadmap/grey-review.md](../../../../docs/roadmap/grey-review.md)). Garousi's full method stays in the other folders of this module, on the Multivocal Literature Review card. Until the last step of the plan is done, the lean review opens only where the multivocal module is in preview (Development), and the grey card in production keeps its current review.

A lean run keeps its plan in `web-plan.json`, not in `multivocal-plan.json`, so a run planned with Garousi's method is never read as a web run and keeps its own pages. The Tavily search itself is in `../GreySources/TavilySource.cs`.

| File | What it does |
|---|---|
| `WebReviewPlan.cs` | The one-screen plan: the question, dates, sites, hits per string and the search strings, with its checks |
| `WebStringProposer.cs` | The model's three proposed search strings, checked in code |
| `WebProtocolText.cs` | The protocol, written in code before anything is searched |
| `WebReviewPlanner.cs` | Starts a run from a complete plan and keeps `web-plan.json` |
| `WebSearchFile.cs` | `web-search.json`: each search and each hit with its screening decision, with nothing kept of Tavily's answers but addresses |
| `WebScreener.cs` | The single screening of a hit against the question, checked in code |
| `WebSearcher.cs` | Searches with Tavily and screens in the same step, since titles and snippets may only stay in memory |
| `WebPageReader.cs` | Reads each included page into a snapshot with its SHA-256 (`web-pages.json`) |
| `WebFinder.cs` | Lists what each read page says about the question, each finding with a quote checked against the snapshot (`web-findings.json`) |
| `WebFindingsFile.cs` | The shape of `web-findings.json`: kept findings numbered F1, F2 and so on, and the rejected ones with the reason |
| `WebThemer.cs` | Groups the kept findings into at most five themes, checked in code (`web-themes.json`) |
| `WebThemesFile.cs` | The shape of `web-themes.json`, with the findings left out of every theme |
| `WebReportWriter.cs` | Writes the short report: the summary and one paragraph per theme, checked in code; sources numbered in code |
| `WebReportWriter.Check.cs` | Checks every citation of the report against its page's snapshot and repairs it (`web-report.json`, `web-citation-audit.json`), and writes `references.bib` and `references.ris` |
| `WebReportFile.cs` | The shape of `web-report.json`: the checked text, the numbered sources and the counts of the check |
| `WebReportText.cs` | The method and the other words of the report written in code from the run's files |
| `WebReviewRunner.cs` | Runs a planned web review from step to step on the server |
| `WebReviewSetup.cs` | Registers the services, reads `Tavily:ApiKey`, and says where the web review opens (`Opens`), which the privacy page and the model card ask too |
