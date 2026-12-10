# Components/Pages

The routable pages of the site, and the parts that only one page uses. Two names here do not say what the page is, so read this first. `Home.razor` is the New review page at `/review`, not the home page; the home page is `Landing.razor` at `/`. `SpecMatrix.razor` is the report page of a systematic review at `/spec-matrix/{RunId}`, and of a rapid review, whose page is its brief (`SpecMatrixBrief.razor`). Both names are old and stay until the pages move to `Modules/Systematic/`, so that their links, tests and history stay the same.

A page's parts carry its name. `Home.*.cs` and `Home.razor.cs` hold the New review page's state and behaviour, and `HomeKeyDialog.razor` and `HomeRunView.razor` are pieces of it. `SpecMatrix.*.cs` and the `SpecMatrix*.razor` files are the report page's state and sections. `Home.Living.cs` is "Update this review" for a living run. A living review's parts are `SpecMatrix.Living.cs` and `SpecMatrixLiving.razor`, and a quiet living update's page is its note, `SpecMatrixLivingNote.razor`. The same goes for `ApiDocs*`, `Metrics*` and `EmbedReview*`. A Razor component takes its namespace from this folder (`AuBtechReviewAgent.Components.Pages`), so a code-behind here declares it too.

## Which page is which

| Address | File | What the page is |
|---|---|---|
| `/` | `Landing.razor` | The home page: the hero and the looping citation example |
| `/start` | `Start.razor` | The first step of a new review: choose the kind of review |
| `/review`, `/review/{RunId}` | `Home.razor` | The New review page: the composer, the criteria, then the run as it goes |
| `/spec-matrix/{RunId}` | `SpecMatrix.razor` | The report page of a systematic review, as A4 pages with the citation checks |
| `/gallery` | `Gallery.razor` | The catalogue of example reports |
| `/gallery/{Id}` | `GalleryReport.razor` | One report in the gallery, drawn by the report page |
| `/gallery/{Id}/compare` | `GalleryCompare.razor` | Two versions of one gallery review side by side |
| `/verify` | `Verify.razor` | Checks an uploaded run archive against its manifest |
| `/metrics` | `Metrics.razor` | The figures of every finished run on this server |
| `/citation-numbers` | `CitationNumbersPage.razor` | The site's own citation numbers, by quarter and by model |
| `/model-card` | `ModelCard.razor` | What the model decides, how it is checked and where it fails; `ModelCardWeb.razor` adds the web review while it opens |
| `/about` | `About.razor` | Who made TraceableAI, how to cite it, and common questions |
| `/privacy` | `Privacy.razor` | The privacy page, written from what the code does |
| `/accessibility` | `Accessibility.razor` | The accessibility statement |
| `/glossary` | `GlossaryPage.razor` | Every term the app explains, from `Web/Glossary.cs` |
| `/guides/{Slug}` | `GuidePage.razor` | The method guides, held as data in `Web/` |
| `/traceable-literature-review` | `TraceableReviewPage.razor` | What a traceable literature review is |
| `/compare`, `/compare/{Slug}` | `ComparePage.razor` | TraceableAI next to other tools |
| `/docs`, `/docs/{Slug}` | `Wiki.razor` | The developer wiki, rendered from `docs/wiki/` |
| `/docs/api` | `ApiDocs.razor` | The REST API and MCP documentation, only while the API is on |
| `/embed/review` | `EmbedReview.razor` | The review widget for other sites, off until a site is allowed |
| `/error/{Code}` | `StatusError.razor` | The page for an error status |
| `/not-found` | `NotFound.razor` | The page for a missing page |

The design previews under `/design/` are in `Design/`, which has its own README. The multivocal review's pages (`/mlr`, `/mlr-report/{RunId}` and `/mlr-paper/{RunId}`) are in `Modules/Multivocal/Pages/`. The parts of the run view are in `Components/Dashboard/`, and the parts of the report page that the gallery shares are in `Components/Paper/`.
