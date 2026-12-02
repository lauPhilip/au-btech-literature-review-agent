# Embed the review widget

This folder holds a sample page for site owners who want to offer literature reviews to their own visitors without building a form. The widget is a page of TraceableAI, `/embed/review`, that you show in an iframe. Open `index.html` in a browser to see how it looks on a page of another site; the iframe in it points at the public TraceableAI server, which answers only to sites its operator has listed.

The visitor types a short form: search words, which studies to include, an optional objective and their own Mistral API key. The review then runs on TraceableAI, and the widget shows the step it is in, out of seven, with a progress bar. When the review is done, a link opens it in a new tab. The widget also shows the edit key once, which the visitor should keep: it is the only way to stop or change that review later. There are no free runs, and the key of the server is never used.

Your page never sees what the visitor types. The iframe is a page of TraceableAI, so the form, the key and the review all stay between the visitor's browser and TraceableAI. Your page cannot read the iframe, and the iframe cannot read your page.

## What you need to do

Ask the operator of the TraceableAI server to list your site in `Embed:AllowedOrigins`. Until a site is listed, the widget does not exist on that server: its address answers 404. Give the operator your origin exactly as a browser writes it, that is `https://www.example.org`, with the port if it is not the usual one, and with no path and no star. A site on plain `http` is allowed only for `localhost`, for testing.

Then copy the iframe from `index.html` into your page and change its address to the server's. Give it a title, because screen readers read it, and keep the `sandbox` attribute unless you have a reason to drop it. A page of another site that is not listed gets an empty frame, because the browser refuses to show the widget there.

## What the widget does not do

It does not need cookies, so it works in browsers that block third-party cookies. It does not save the key, in the browser or on the server. It is not in the sitemap, it is marked `noindex` and robots.txt asks crawlers to stay away. Everything else about the review, including its limits per hour, is the same as on the main form with a visitor's own key.

The wiki page on the API and MCP server, in `docs/wiki/09-api-and-mcp.md`, has the section on the widget for operators: the setting, the headers and what was checked.
