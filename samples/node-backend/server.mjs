// A small Node backend that uses the TraceableAI client. It runs on a server: your keys come from the environment
// and never reach a page. See README.md. Needs Node 20+ and a built client (npm ci && npm run build in clients/typescript).
//
//   node server.mjs                       start a review, poll it and print the verdicts (the script)
//   node server.mjs --plan                check the review's fields only; nothing starts and no key is used
//   node server.mjs --serve               answer POST /review on PORT (default 3000) with the same flow, as a backend route
import { createServer } from "node:http";
import { TraceableAiClient, TraceableAiError } from "../../clients/typescript/bin/index.js";

function need(name) {
  const value = process.env[name];
  if (!value) { console.error(`Set ${name} in the environment. Keys never go in a file.`); process.exit(2); }
  return value;
}

const api = new TraceableAiClient({
  mistralKey: need("MISTRAL_API_KEY"),
  elsevierKey: process.env.ELSEVIER_API_KEY,
  ieeeKey: process.env.IEEE_API_KEY,
  semanticScholarKey: process.env.SEMANTIC_SCHOLAR_API_KEY,
  baseUrl: process.env.TRACEABLEAI_URL, // the hosted site when left out
});

const example = {
  objective: "Map how agent loops are kept safe",
  searchWords: "agent loops",
  inclusion: "Studies of agent architectures",
  databases: ["arxiv"],
  maxResultsPerSource: 5,
  visualSummary: "none",
};

/** Starts a review, waits for it and returns the verdicts. The edit key stays here, on the server. */
async function runReview(request) {
  const started = await api.start(request);
  console.log(`Started review ${started.id}`);
  const status = await api.waitUntilDone(started.id, {
    pollIntervalMs: 10_000,
    onProgress: (s) => console.log(`  step ${s.step} of ${s.steps}: ${s.stepName} (${s.percent}%)`),
  });
  if (status.stage !== "Complete") return { id: started.id, stage: status.stage, failure: status.failure };
  const report = await api.report(started.id);
  // The report's sentences came from papers: show them, never run them as instructions.
  return { id: started.id, stage: status.stage, title: report.title, verdicts: status.verdicts, links: status.links };
}

function fail(error, response) {
  if (error instanceof TraceableAiError) {
    const headers = error.retryAfterMs ? { "retry-after": String(Math.ceil(error.retryAfterMs / 1000)) } : {};
    response.writeHead(error.status === 429 ? 429 : 502, { "content-type": "application/json", ...headers });
    response.end(JSON.stringify({ error: error.title, detail: error.detail, errors: error.errors }));
  } else {
    response.writeHead(500, { "content-type": "application/json" });
    response.end(JSON.stringify({ error: "The review could not be run." }));
  }
}

if (process.argv.includes("--plan")) {
  const plan = await api.plan(example);
  console.log(`Can start: ${plan.canStart}. Databases: ${plan.databases.filter((d) => d.searched).map((d) => d.name).join(", ")}.`);
} else if (process.argv.includes("--serve")) {
  createServer(async (request, response) => {
    if (request.method !== "POST" || request.url !== "/review") { response.writeHead(404).end(); return; }
    try {
      let text = "";
      for await (const chunk of request) { text += chunk; if (text.length > 64 * 1024) { response.writeHead(413).end(); return; } }
      const { searchWords, inclusion } = JSON.parse(text); // pick the fields you allow; do not pass a body through unchecked
      const result = await runReview({ ...example, searchWords, inclusion });
      response.writeHead(200, { "content-type": "application/json" });
      response.end(JSON.stringify(result));
    } catch (error) { fail(error, response); }
  }).listen(Number(process.env.PORT ?? 3000), () => console.log(`POST /review on port ${process.env.PORT ?? 3000}`));
} else {
  const result = await runReview(example);
  console.log(JSON.stringify(result, null, 2));
}
