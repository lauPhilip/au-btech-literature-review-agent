# Modules/Multivocal/GreySources

The free grey literature searches of the multivocal review. Each search is a class behind `IGreySource` (in `GreySource.cs`), and `GreySourceCatalog.cs` says which of the plan's searches are built. `MultivocalSearcher.cs` in the folder above runs them for a planned run and saves every raw answer with its SHA-256.

| File | What it searches or does |
|---|---|
| `GreySource.cs` | One grey source found by a search, the `IGreySource` contract and the shared HTTP client |
| `GreySourceCatalog.cs` | The searches that are built, by their key in the plan |
| `StackExchangeSource.cs` | Questions on a Stack Exchange site, through the Stack Exchange API |
| `StackExchangeText.cs` | The text of a question and its answers from the API, since Stack Overflow refuses page requests |
| `GitHubSource.cs` | Repositories on GitHub, through its search API |
| `HackerNewsSource.cs` | Stories on Hacker News, through the search API that Algolia runs |
| `OpenAlexGreySource.cs` | Reports, theses and standards in OpenAlex |
| `ZenodoSource.cs` | Reports, theses and white papers on Zenodo |
| `TavilySource.cs` | Web pages found by the Tavily search API, for the lean grey literature review; keeps only the hits' addresses, as Tavily's terms require |
| `WebSearchFilter.cs` | The dates and sites a lean grey literature review limits its web search to |
| `GreyJson.cs` | Small readers for API answers whose fields may be missing |

A new grey search is a class here, an entry in the catalogue and tests in `AuBtechReviewAgent.Tests/Modules/Multivocal/`. The searches and their limits are on [wiki page 19](../../../../docs/wiki/19-multivocal-run-folder.md).
