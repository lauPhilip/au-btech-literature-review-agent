# Modules/Multivocal/Search

The search of a run and the pages it keeps. The grey searches themselves are in `GreySources/`, and the fetching of a page in `WebPages/`; both have their own README.

| File | What it does |
|---|---|
| `MultivocalSearcher.cs` | Runs the grey searches with the plan's strings and stopping rule, and writes `multivocal-ledger.json` |
| `MultivocalSearcher.Formal.cs` | The formal pool's search in the academic databases |
| `MultivocalPages.cs` | Keeps the text of each found source's page, through `WebPages/` |
| `MultivocalPages.StackExchange.cs` | Keeps a Stack Exchange question from the API, since the site refuses page requests |
| `MultivocalPages.Formal.cs` | Keeps a formal source's open full text |

The ledger and the page snapshots are described on [wiki page 19](../../../../docs/wiki/19-multivocal-run-folder.md).
