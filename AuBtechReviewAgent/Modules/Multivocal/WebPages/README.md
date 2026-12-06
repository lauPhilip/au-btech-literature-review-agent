# Modules/Multivocal/WebPages

Fetching the web page of a grey source and keeping its readable text, so that every quote and citation check can be repeated against the page as it was. `Search/MultivocalPages.cs` in the module folder uses it for every found source.

| File | What it does |
|---|---|
| `PageFetcher.cs` | Fetches a page politely and safely: robots.txt first, each site paced |
| `PageFetcher.Robots.cs` | Reads a site's robots.txt once and keeps it for a day |
| `PageFetcher.Network.cs` | Connects to public addresses only, with the guard in `Web/PublicNetwork.cs` |
| `RobotsRules.cs` | The rules of one site's robots.txt for this app, read as RFC 9309 says |
| `PageText.cs` | The readable text of a page, as kept in its snapshot |

What is kept of a page, and what goes into the archive, is on [wiki page 19](../../../../docs/wiki/19-multivocal-run-folder.md).
