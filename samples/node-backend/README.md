# Node backend sample

This sample shows a Node backend that starts a TraceableAI review, polls it and prints the verdicts of the citation checks. It uses the TypeScript client in `clients/typescript`. The client belongs on a server. Every call carries your own Mistral key, and the API has no CORS on purpose, so a page in a browser must never call it. Let the page call your own backend instead, as `--serve` does.

Build the client once with `npm ci && npm run build` in `clients/typescript`. Then set your keys in the environment and run the script from this folder. `MISTRAL_API_KEY` is required. `ELSEVIER_API_KEY`, `IEEE_API_KEY` and `SEMANTIC_SCHOLAR_API_KEY` are optional, and a database whose key you leave out falls back to the server's. `TRACEABLEAI_URL` points the client at another site, such as `http://localhost:5038` while you run the app yourself. The keys come from the environment only; nothing in this folder reads them from a file, and none should ever be committed.

```bash
export MISTRAL_API_KEY=...        # your own key
node server.mjs                   # start a review, poll it, print the verdicts
node server.mjs --plan            # check the fields only; nothing starts
node server.mjs --serve           # POST /review answers with the same flow
```

A review takes minutes. The script waits for it, which is fine for a job. A real backend route should answer at once with the review's id and keep the edit key on the server, then let your page ask for the status. The `--serve` route waits only to keep the sample short. It also picks the two fields it allows from the body instead of passing the body through, because text from your users is data and the API checks it again.
