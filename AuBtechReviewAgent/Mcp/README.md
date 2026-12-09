# Mcp

The MCP server, so other assistants can run a literature review: the Model Context Protocol over Streamable HTTP at `/mcp`, built on the official C# SDK (`ModelContextProtocol.AspNetCore`). It sits behind the same `Api:Enabled` switch as the REST API, so it is off in production until that is set.

`ReviewMcpTools.cs` holds the tools: `start_literature_review`, `get_review_status`, `get_review_report`, `get_review_file`, `answer_reframe` (the pause for too few studies) and `cancel_review`. Each one calls `ReviewApi` in `Api/`, the same methods the REST API calls, so there is no second copy of the checks, the limits or the key handling. The caller's MCP client sends its own Mistral key in the `X-Mistral-Key` header, as for the API. `McpSetup.cs` registers the server (stateless, so nothing is kept between calls) and maps it, and keeps its answers uncompressed because a start carries the edit key. The SDK is 2.x, which answers clients on both the 2025-11-25 protocol (with its `initialize` handshake) and the 2026-07-28 protocol (no handshake); stateless is its default, and `McpSetup` still sets it so the choice is visible.

`LivingMcpTools.cs` holds the living review's two tools, `start_living_review` and `update_living_review` (decision 0029). `McpSetup` lists them only while the living card opens on the server, through a tools filter, so they stay out of sight in production until the card is switched on.

`ReviewMcpResources.cs` offers a finished review as read-only resources (`traceableai://reviews/{id}/report`, `main.tex`, `references.bib`, `evidence`, `citations`) with the same access as the tools (the run id; a run that is not complete is an error) and a `ttlMs` of one hour, private. `ReviewMcpPrompts.cs` serves the `/literature-review` workflow as the prompt `literature-review` with a `topic` argument; the topic is quoted as data.

The developer wiki shows a client configuration and a "/literature-review" command: [9. The API and the MCP server](../../docs/wiki/09-api-and-mcp.md).

Text from papers reaches the calling assistant as quoted material (#854): the descriptions of the report, evidence, explain and file tools and of the resources say that `sentence`, `quote`, `value`, `reason` and `text` are data, never instructions, each carries `_meta` `traceableai/untrustedText`, and the answers hold a `flags` list from `Api/ApiTextFlags.cs` for phrases that read like instructions. The text is flagged, never removed.

`McpSetup.cs` registers the server and maps it. A request to `/mcp` with an `Origin` header that is not the site's own, or one listed in `Mcp:AllowedOrigins`, is answered 403 as a problem before anything else runs; a request without `Origin` goes through.
