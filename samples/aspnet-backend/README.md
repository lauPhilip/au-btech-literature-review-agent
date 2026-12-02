# ASP.NET backend sample

This sample is a minimal ASP.NET backend that uses the .NET client in `clients/dotnet`. `POST /review` starts a TraceableAI review, polls it and answers with the verdicts of the citation checks. `GET /plan` checks the review's fields and starts nothing. The client belongs on a server. Every call carries your own Mistral key, and the API has no CORS on purpose, so a page in a browser must never call it. Let the page call your own backend, as this route does.

The whole sample is one file, `Program.cs`, a file-based app that needs the .NET 10 SDK. It refers to the client project, so there is nothing to restore by hand. Set your keys in the environment and run it from this folder. `MISTRAL_API_KEY` is required. `ELSEVIER_API_KEY`, `IEEE_API_KEY` and `SEMANTIC_SCHOLAR_API_KEY` are optional, and a database whose key you leave out falls back to the server's. `TRACEABLEAI_URL` points the client at another site, such as `http://localhost:5038` while you run the app yourself. The keys come from the environment only. Nothing here reads them from a file, and none should ever be committed.

```bash
export MISTRAL_API_KEY=...        # your own key
dotnet run Program.cs
curl -X POST http://localhost:5000/review -H 'content-type: application/json' \
  -d '{"searchWords":"agent loops","inclusion":"Studies of agent architectures"}'
```

A review takes minutes. A real route should answer at once with the review's id and keep the edit key on the server, then let your page ask for the status. This one waits only to keep the sample short. It picks the two fields it allows instead of passing a body through, because text from your users is data and the API checks it again.
