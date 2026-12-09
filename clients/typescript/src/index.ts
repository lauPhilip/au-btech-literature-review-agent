// TraceableAI client for a site's SERVER (Node 20+, Bun, Deno, workers): no runtime dependencies, global fetch.
// Never use it in a browser: every start carries the caller's own Mistral key in X-Mistral-Key, and the API has no
// CORS on purpose, so a browser call would expose that key. The constructor refuses to run where a window exists.
// The request and answer types come from clients/openapi/v1.json (npm run generate); this file is the small hand-written part.
import type { components } from "./schema.js";

type Schemas = components["schemas"];

// The API describes an integer as "number or string" (the framework allows both); on the wire it is always a number.
type Whole<T> = [number, string] extends [T, T] ? Exclude<T, string> : WholeOf<T>;
type WholeOf<T> = T extends readonly (infer U)[] ? Whole<U>[] : T extends object ? { [K in keyof T]: Whole<T[K]> } : T;

export type StartReviewRequest = Whole<Schemas["StartReviewBody"]>;
export type ReviewStarted = Whole<Schemas["ReviewStarted"]>;
export type ReviewStatus = Whole<Schemas["ReviewStatus"]>;
export type ReviewDownloads = Whole<Schemas["ReviewDownloads"]>;
export type ReviewReport = Whole<Schemas["ApiReviewReport"]>;
export type ReviewEvidence = Whole<Schemas["ApiReviewEvidence"]>;
export type ReviewCitations = Whole<Schemas["ApiReviewCitations"]>;
export type ReviewPlan = Whole<Schemas["ApiReviewPlan"]>;
export type ReviewCancelled = Whole<Schemas["ReviewCancelled"]>;
export type ReframeAnswered = Whole<Schemas["ReframeAnswered"]>;

export const API_VERSION = "v1";
export const DEFAULT_BASE_URL = "https://au-btech-literature-review-agent.dk";
export const FINISHED_STAGES = ["Complete", "Failed", "Cancelled"] as const;

export type DownloadKind = "archive" | "bibtex" | "ris" | "screenedRis" | "protocol";

export interface ClientOptions {
  /** Your own Mistral key. The API never uses the server's. */
  mistralKey: string;
  elsevierKey?: string;
  ieeeKey?: string;
  semanticScholarKey?: string;
  /** The site's address; the hosted site when left out. Plain http is allowed for localhost only. */
  baseUrl?: string;
  /** A fetch to use instead of the global one, such as one with a proxy or a test double. */
  fetch?: typeof fetch;
}

export interface CallOptions { signal?: AbortSignal }

export interface WaitOptions extends CallOptions {
  /** Milliseconds between two looks at the status (default 5000). */
  pollIntervalMs?: number;
  /** Called with every status that was read. */
  onProgress?: (status: ReviewStatus) => void;
}

type Init = CallOptions & { body?: unknown; keys?: boolean; headers?: Record<string, string> };

export interface ReviewFile { content: Uint8Array; mediaType: string | null; fileName: string | null }

/** Every error of the API: the RFC 9457 problem the server sent (status, title, detail and the lists that go with some). */
export class TraceableAiError extends Error {
  readonly status: number;
  readonly title: string;
  readonly detail: string | undefined;
  /** The fields of a 400 that are wrong. */
  readonly errors: string[];
  /** The phrases of a 422 that read like instructions. */
  readonly flags: string[];
  /** The stage a 409 names. */
  readonly stage: string | undefined;
  /** How long a 429 or 503 asks to wait, in milliseconds. */
  readonly retryAfterMs: number | undefined;

  constructor(init: { status: number; title: string; detail?: string; errors?: string[]; flags?: string[]; stage?: string; retryAfterMs?: number }) {
    super(init.detail ? `${init.title} (${init.status}): ${init.detail}` : `${init.title} (${init.status})`);
    this.name = "TraceableAiError";
    this.status = init.status;
    this.title = init.title;
    this.detail = init.detail;
    this.errors = init.errors ?? [];
    this.flags = init.flags ?? [];
    this.stage = init.stage;
    this.retryAfterMs = init.retryAfterMs;
  }
}

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export class TraceableAiClient {
  readonly #keys: Record<string, string>;
  readonly #base: URL;
  readonly #fetch: typeof fetch;

  constructor(options: ClientOptions) {
    const g = globalThis as { window?: unknown; document?: unknown };
    if (g.window !== undefined || g.document !== undefined) {
      throw new Error(
        "TraceableAI's client must run on your server, not in a browser. Every call carries your own Mistral key, " +
          "and the API has no CORS on purpose, so a browser call would expose the key. Call your own backend from the page instead.");
    }
    if (!options?.mistralKey?.trim()) throw new TypeError("Your own Mistral key is required: the API never uses the server's.");
    this.#base = new URL(options.baseUrl ?? DEFAULT_BASE_URL);
    const local = ["localhost", "127.0.0.1", "[::1]"].includes(this.#base.hostname);
    if (this.#base.protocol !== "https:" && !(this.#base.protocol === "http:" && local))
      throw new TypeError("The address must be https, because every start carries a key. Plain http is allowed for localhost only.");
    this.#fetch = options.fetch ?? globalThis.fetch;
    if (typeof this.#fetch !== "function") throw new Error("No fetch found. Use Node 20 or newer, or pass your own in the options.");
    this.#keys = { "X-Mistral-Key": options.mistralKey.trim() };
    if (options.elsevierKey?.trim()) this.#keys["X-Elsevier-Key"] = options.elsevierKey.trim();
    if (options.ieeeKey?.trim()) this.#keys["X-Ieee-Key"] = options.ieeeKey.trim();
    if (options.semanticScholarKey?.trim()) this.#keys["X-Semantic-Scholar-Key"] = options.semanticScholarKey.trim();
  }

  /** Starts a review. Keep the edit key from the answer: it is the only way to cancel the review. */
  start(request: StartReviewRequest, options?: CallOptions): Promise<ReviewStarted> {
    return this.#call("POST", "/api/v1/reviews", { body: request, keys: true, ...options });
  }

  /** Starts the next version of a finished living review with its edit key; the update repeats that version's own search. */
  updateLivingReview(id: string, editKey: string, options?: CallOptions): Promise<ReviewStarted> {
    if (!editKey?.trim()) throw new TypeError("The edit key came back when the review started.");
    return this.#call("POST", "/api/v1/reviews", { body: { updatesRun: guid(id) }, keys: true, headers: { "X-Edit-Key": editKey.trim() }, ...options });
  }

  /** What a start would do, with nothing started. The Mistral key is needed but not used. */
  plan(request: StartReviewRequest, options?: CallOptions): Promise<ReviewPlan> {
    return this.#call("POST", "/api/v1/reviews/plan", { body: request, keys: true, ...options });
  }

  status(id: string, options?: CallOptions): Promise<ReviewStatus> {
    return this.#call("GET", `/api/v1/reviews/${guid(id)}`, options);
  }

  /**
   * Reads the status until the review is Complete, Failed or Cancelled and returns that status (a Failed review is returned, not
   * thrown). A 429 waits for the time its Retry-After names and goes on. Abort the signal to stop waiting; the review keeps running.
   */
  async waitUntilDone(id: string, options: WaitOptions = {}): Promise<ReviewStatus> {
    const interval = options.pollIntervalMs ?? 5000;
    for (;;) {
      options.signal?.throwIfAborted();
      let delay = interval;
      try {
        const status = await this.status(id, { signal: options.signal });
        options.onProgress?.(status);
        if ((FINISHED_STAGES as readonly string[]).includes(status.stage)) return status;
      } catch (error) {
        if (!(error instanceof TraceableAiError) || error.status !== 429) throw error;
        delay = error.retryAfterMs ?? interval;
      }
      await sleep(delay, options.signal);
    }
  }

  /** The finished report as data. A review that is not complete answers 409. */
  report(id: string, options?: CallOptions): Promise<ReviewReport> {
    return this.#call("GET", `/api/v1/reviews/${guid(id)}/report`, options);
  }

  /** Each included study's extracted values and the verbatim quotes behind them. */
  evidence(id: string, options?: CallOptions): Promise<ReviewEvidence> {
    return this.#call("GET", `/api/v1/reviews/${guid(id)}/evidence`, options);
  }

  /** Every cited sentence with its verdict, reason and quote. */
  citations(id: string, options?: CallOptions): Promise<ReviewCitations> {
    return this.#call("GET", `/api/v1/reviews/${guid(id)}/citations`, options);
  }

  /** Asks a queued or running review to stop. It ends as Cancelled at its next safe point. */
  cancel(id: string, editKey: string, reason?: string, options?: CallOptions): Promise<ReviewCancelled> {
    if (!editKey?.trim()) throw new TypeError("The edit key came back when the review started.");
    const query = reason?.trim() ? `?reason=${encodeURIComponent(reason)}` : "";
    return this.#call("DELETE", `/api/v1/reviews/${guid(id)}${query}`, { headers: { "X-Edit-Key": editKey.trim() }, ...options });
  }

  /**
   * Answers a review paused because screening kept too few studies (status.reframe.waiting): go on with the studies found when no
   * query is given, or stop it so a new review can search with the query (send it as searchWords, with this id as reframesRun).
   */
  answerReframe(id: string, editKey: string, query?: string, options?: CallOptions): Promise<ReframeAnswered> {
    if (!editKey?.trim()) throw new TypeError("The edit key came back when the review started.");
    const body = query?.trim() ? { query } : { continue: true };
    return this.#call("POST", `/api/v1/reviews/${guid(id)}/reframe`, { body, headers: { "X-Edit-Key": editKey.trim() }, ...options });
  }

  /**
   * Downloads a file of a finished review: the address from the status's downloads, or the downloads and the kind. Only the path
   * of the address is used, and only a path under /api/workspace/, asked of this client's own site.
   */
  async file(address: string | ReviewDownloads, kind?: DownloadKind, options?: CallOptions): Promise<ReviewFile> {
    const named: Record<DownloadKind, keyof ReviewDownloads> = { archive: "archive", bibtex: "bibTex", ris: "ris", screenedRis: "screenedRis", protocol: "protocol" };
    const text = typeof address === "string" ? address : address[named[kind ?? "archive"]];
    let path: string;
    try { path = new URL(text, this.#base).pathname; } catch { path = ""; }
    if (!path.startsWith("/api/workspace/") || path.includes("..") || text.includes("?"))
      throw new TypeError("Use an address from the review's downloads.");
    const response = await this.#send("GET", path, options ?? {});
    const disposition = response.headers.get("content-disposition") ?? "";
    return {
      content: new Uint8Array(await response.arrayBuffer()),
      mediaType: response.headers.get("content-type"),
      fileName: /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposition)?.[1] ?? null,
    };
  }

  async #call<T>(method: string, path: string, init: Init = {}): Promise<T> {
    const response = await this.#send(method, path, init);
    try {
      return (await response.json()) as T;
    } catch {
      throw new TraceableAiError({ status: response.status, title: "The answer was not what the client expects",
        detail: "The server did not answer in the shape of /api/v1. Check the address, and that the client and the server are on the same API version." });
    }
  }

  async #send(method: string, path: string, init: Init): Promise<Response> {
    const headers: Record<string, string> = { accept: "application/json", ...(init.keys ? this.#keys : {}), ...init.headers };
    if (init.body !== undefined) headers["content-type"] = "application/json";
    const response = await this.#fetch(new URL(path, this.#base), {
      method, headers, signal: init.signal, redirect: "error",
      body: init.body === undefined ? undefined : JSON.stringify(init.body),
    });
    if (!response.ok) throw await problemOf(response);
    return response;
  }

  // Nothing but the address is printed: the keys live in a private field and never reach a log line.
  toJSON(): object { return { baseUrl: this.#base.origin }; }
}

function guid(id: string): string {
  if (!GUID.test(id)) throw new TypeError("A review id is a GUID, as the start answered it.");
  return id;
}

function sleep(ms: number, signal?: AbortSignal): Promise<void> {
  return new Promise((resolve, reject) => {
    if (signal?.aborted) return reject(signal.reason);
    const timer = setTimeout(() => { signal?.removeEventListener("abort", stop); resolve(); }, ms);
    const stop = () => { clearTimeout(timer); reject(signal!.reason); };
    signal?.addEventListener("abort", stop, { once: true });
  });
}

async function problemOf(response: Response): Promise<TraceableAiError> {
  const header = response.headers.get("retry-after");
  let retryAfterMs: number | undefined;
  if (header) {
    const seconds = Number(header);
    retryAfterMs = Number.isFinite(seconds) ? seconds * 1000 : Date.parse(header) - Date.now();
  }
  const init: ConstructorParameters<typeof TraceableAiError>[0] = { status: response.status, title: response.statusText || `HTTP ${response.status}` };
  try {
    const body: unknown = await response.json();
    if (body && typeof body === "object") {
      const p = body as Record<string, unknown>;
      if (typeof p.title === "string") init.title = p.title;
      if (typeof p.detail === "string") init.detail = p.detail;
      if (typeof p.stage === "string") init.stage = p.stage;
      const strings = (v: unknown) => (Array.isArray(v) ? v.filter((s): s is string => typeof s === "string") : undefined);
      init.errors = strings(p.errors);
      init.flags = strings(p.flags);
      if (retryAfterMs === undefined && typeof p.retryAfterSeconds === "number") retryAfterMs = p.retryAfterSeconds * 1000;
    }
  } catch {
    // A proxy's page, not a problem: the status and its reason phrase are all there is to say.
  }
  if (retryAfterMs !== undefined && retryAfterMs > 0) init.retryAfterMs = retryAfterMs;
  return new TraceableAiError(init);
}
