# Components

The Blazor interface of the site. A Razor component takes its namespace from its folder, so the subfolders here are namespaces too (`AuBtechReviewAgent.Components.Pages` and so on): moving a `.razor` file changes how it is named, and its code-behind must change with it.

| Path | What is here |
|---|---|
| `App.razor` | The root document of every page: the head, the theme and the scripts |
| `Routes.razor` | The router: it finds every page in the app, with `AppLayout` as the default frame and `NotFound` for a missing page |
| `_Imports.razor` | The usings that every component in this folder gets |
| `Pages/` | The routable pages, with a table of which page is at which address |
| `Dashboard/` | The parts of the New review page: the composer, the criteria and the run view |
| `Paper/` | The parts of a review's paper page that every kind of review shares |
| `Gallery/` | The public gallery of example reports, and the offer to add a report to it |
| `Layout/` | The frame every page shares: header, footer, page templates and small shared parts |
| `Landing/` | The example on the home page |

The multivocal review's own pages are not here: they are in `Modules/Multivocal/Pages/`, which gets its usings from `Modules/_Imports.razor`. Read each folder's README for its files, and [wiki page 6](../../docs/wiki/06-web-app-and-operations.md) for the pages, the dashboard and the shared design.
