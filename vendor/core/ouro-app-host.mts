// The app-host message shapes in docs/decisions/2026-12-29-app-host.md.
// A preview: it can change without notice until an app has shipped with it on iPhone, Android and the web.
// It imports only composed.mts and screen.mts, whose checks say what an event and a tree may hold.

import { PRESS_ORIGINS, tooNestedAt, type ComposedNode, type TreeProblem } from "../composed/ouro-composed.mts";
import { screenTreeProblems, type ScreenCatalog, type ScreenEventMessage } from "../composed/ouro-screen.mts";

export const APP_HOST_VERSION = 2 as const;
export const INT64_MIN = -(1n << 63n);
export const INT64_MAX = (1n << 63n) - 1n;
export type Timestamp = number | bigint;
export type Json = null | boolean | number | bigint | string | Json[] | { [key: string]: Json };
export type JobError = "missing" | "damaged" | "locked" | "offline" | "refused" | "timed-out" | "cancelled" | "unsupported";
export const JOB_ERRORS: readonly JobError[] = ["missing", "damaged", "locked", "offline", "refused", "timed-out", "cancelled", "unsupported"];

type JsonReviverWithSource = (key: string, value: unknown, context?: { source?: string }) => unknown;
const parseJsonWithSource = JSON.parse as unknown as (text: string, reviver: JsonReviverWithSource) => unknown;

/** Parse JSON without rounding signed 64-bit integer values that JavaScript numbers cannot represent. */
export function parseAppHostJson(text: string): unknown {
  return parseJsonWithSource(text, (_key, value, context) => {
    const source = context?.source;
    if (typeof value !== "number" || !source || !/^-?(?:0|[1-9]\d*)$/.test(source) || Number.isSafeInteger(value)) return value;
    const exact = BigInt(source);
    return exact >= INT64_MIN && exact <= INT64_MAX ? exact : value;
  });
}

/** Serialize protocol JSON, emitting bigint values as exact JSON integer literals. Bytes throw: only `packAppHost` sends those. */
export function stringifyAppHostJson(value: Json): string {
  return stringify(value);
}

function stringify(value: unknown, bytesAs?: (bytes: Uint8Array) => string): string {
  const active = new Set<object>();
  const encode = (current: unknown, depth: number, inArray = false): string => {
    if (depth > 100) throw new TypeError("JSON exceeds 100 levels");
    if (current === undefined) {
      if (inArray) return "null";
      throw new TypeError("root JSON value cannot be undefined");
    }
    if (current === null || typeof current === "boolean" || typeof current === "string") return JSON.stringify(current);
    if (typeof current === "bigint") {
      if (current < INT64_MIN || current > INT64_MAX) throw new TypeError("integer is outside the signed 64-bit range");
      return current.toString();
    }
    if (typeof current === "number") {
      if (!Number.isFinite(current) || (Number.isInteger(current) && !Number.isSafeInteger(current))) {
        throw new TypeError("number must be finite and exactly representable");
      }
      return JSON.stringify(current);
    }
    if (bytesAs && current instanceof Uint8Array) return bytesAs(current);
    if (active.has(current)) throw new TypeError("JSON contains a cycle");
    active.add(current);
    try {
      if (Array.isArray(current)) return `[${current.map((item) => encode(item, depth + 1, true)).join(",")}]`;
      if (!object(current)) throw new TypeError("JSON objects must be plain objects");
      return `{${Object.keys(current).filter((key) => current[key] !== undefined)
        .map((key) => `${JSON.stringify(key)}:${encode(current[key], depth + 1)}`).join(",")}}`;
    } finally {
      active.delete(current);
    }
  };
  return encode(value, 0);
}

/**
 * A message or a reply on its way between a host and its brain. Bytes never go through the JSON: a field that holds them
 * has their place in `bytes` instead, counted from 0, and no two fields name the same place. standard/hx/app-host.md
 * lists those fields. Copy the arrays once, or transfer one that has its buffer to itself and that nothing needs any more.
 */
export interface AppHostPacket { json: string; bytes: Uint8Array[] }

/** Packs a checked message or reply. Its bytes are listed in the order their fields come. */
export function packAppHost(value: Message | Reply): AppHostPacket {
  const bytes: Uint8Array[] = [];
  return { json: stringify(value, (one) => String(bytes.push(one) - 1)), bytes };
}

const BYTE_FIELDS: Record<string, string> = { request: "body", "file-write": "bytes", "key-write": "bytes" };
const BYTE_RESULTS = ["file-read", "key-read", "random"];
// A place that isn't in the list, or that an earlier field took, stays a number, and the checks below refuse it as they do
// any wrong value. If two jobs could share an array, handing over the first one's would leave the second with nothing.
const filler = (bytes: unknown) => {
  const left: unknown[] = Array.isArray(bytes) ? [...bytes] : [];
  return (holder: unknown, field: string): void => {
    if (!object(holder) || !Object.hasOwn(holder, field)) return;
    const place = holder[field];
    if (typeof place !== "number" || !(left[place] instanceof Uint8Array)) return;
    holder[field] = left[place];
    left[place] = undefined;
  };
};

/** Reads a reply. What comes back is untrusted: give it to `replyProblems`. Throws when the text isn't JSON. */
export function unpackAppHostReply({ json, bytes }: AppHostPacket): unknown {
  const reply = parseAppHostJson(json), fill = filler(bytes);
  if (object(reply) && Array.isArray(reply.jobs)) for (const one of reply.jobs) {
    if (object(one) && typeof one.kind === "string" && Object.hasOwn(BYTE_FIELDS, one.kind)) fill(one.input, BYTE_FIELDS[one.kind]!);
  }
  return reply;
}

/** Reads a message, for a brain in JavaScript. An answer's bytes are found by the kind of the job it answers. */
export function unpackAppHostMessage({ json, bytes }: AppHostPacket, answeredKind?: string): unknown {
  const message = parseAppHostJson(json), fill = filler(bytes);
  if (!object(message)) return message;
  if (message.type === "start") fill(message, "seed");
  if (message.type === "answer" && object(message.result)) {
    if (answeredKind === "request") fill(message.result.value, "body");
    else if (BYTE_RESULTS.includes(answeredKind ?? "")) fill(message.result, "value");
  }
  return message;
}

/** Reads a file of cases, where bytes are written `{"$bytes": "<base64>"}`. No message holds that: it's only for the cases. */
export function parseAppHostCases(text: string): unknown {
  const read = (value: unknown): unknown => {
    if (Array.isArray(value)) return value.map(read);
    if (!object(value)) return value;
    if (typeof value.$bytes === "string") return Uint8Array.from(atob(value.$bytes), (c) => c.charCodeAt(0));
    return Object.fromEntries(Object.entries(value).map(([key, inner]) => [key, read(inner)]));
  };
  return read(parseAppHostJson(text));
}

/** Writes a value as the cases do. */
export function stringifyAppHostCase(value: unknown): string {
  return stringify(value, (bytes) => `{"$bytes":${JSON.stringify(btoa(Array.from(bytes, (b) => String.fromCharCode(b)).join("")))}}`);
}

export interface DeviceState {
  timeZone: string;
  language: string;
  network: "online" | "offline";
  textSize: number;
  reducedMotion: boolean;
}

export type DeviceChange =
  | { change: "link"; value: string }
  | { change: "push"; value: Json }
  | { change: "back" }
  | { change: "timeZone" | "language"; value: string }
  | { change: "network"; value: DeviceState["network"] }
  | { change: "textSize"; value: number }
  | { change: "reducedMotion"; value: boolean };

type Envelope = { v: typeof APP_HOST_VERSION; now: Timestamp };
export type Message =
  | (Envelope & { type: "start"; capabilities: string[]; link: string | null; seed: Uint8Array; device: DeviceState })
  // What a person did, once `screenEventProblems` has found nothing wrong with it. The host checks it when its turn comes.
  | (Envelope & { type: "event" } & ScreenEventMessage)
  | (Envelope & { type: "answer"; id: string; result: { ok: true; value: Json | Uint8Array | JobResults["request"] } | { ok: false; error: JobError } })
  | (Envelope & { type: "wake" })
  | (Envelope & { type: "errand"; id: string; value: Json })
  | (Envelope & { type: "life"; state: "foreground" | "background" | "closing" })
  | (Envelope & { type: "device" } & DeviceChange);

export interface JobInputs {
  request: { url: string; method: string; headers: Record<string, string>; body?: Uint8Array } &
    ({ retryable: true; idempotencyKey: string } | { retryable: false; idempotencyKey?: string });
  "file-read": { path: string };
  "file-write": { path: string; bytes: Uint8Array };
  "file-delete": { path: string };
  "setting-read": { key: string };
  "setting-write": { key: string; value: Json };
  "key-read": { key: string };
  "key-write": { key: string; bytes: Uint8Array };
  random: { count: number };
  action: { name: string; input: Json };
}
export const JOB_ERRORS_BY_KIND = {
  request: ["damaged", "offline", "refused", "timed-out", "cancelled", "unsupported"],
  "file-read": ["missing", "damaged", "locked", "refused", "timed-out", "cancelled", "unsupported"],
  "file-write": ["missing", "damaged", "locked", "refused", "timed-out", "cancelled", "unsupported"],
  "file-delete": ["missing", "locked", "refused", "timed-out", "cancelled", "unsupported"],
  "setting-read": ["missing", "damaged", "locked", "refused", "timed-out", "cancelled", "unsupported"],
  "setting-write": ["missing", "damaged", "locked", "refused", "timed-out", "cancelled", "unsupported"],
  "key-read": ["missing", "damaged", "locked", "refused", "timed-out", "cancelled", "unsupported"],
  "key-write": ["missing", "damaged", "locked", "refused", "timed-out", "cancelled", "unsupported"],
  random: ["refused", "timed-out", "cancelled", "unsupported"],
  action: ["missing", "damaged", "locked", "offline", "refused", "timed-out", "cancelled", "unsupported"],
} as const satisfies Record<keyof JobInputs, readonly JobError[]>;
/** The jobs that change the store. The host keeps the lock while one runs, and one that lands moves the store on. */
export const STORE_JOBS = ["file-write", "file-delete", "setting-write", "key-write"] as const satisfies readonly (keyof JobInputs)[];
// The job id relates an answer to its kind; these are the successful values for each kind.
export interface JobResults {
  request: { status: number; headers: Record<string, string>; body: Uint8Array };
  "file-read": Uint8Array;
  "file-write": null;
  "file-delete": null;
  "setting-read": Json;
  "setting-write": null;
  "key-read": Uint8Array;
  "key-write": null;
  random: Uint8Array;
  action: Json;
}
export type JobAnswer<K extends keyof JobResults> = Envelope & {
  type: "answer";
  id: string;
  result: { ok: true; value: JobResults[K] } | { ok: false; error: (typeof JOB_ERRORS_BY_KIND)[K][number] };
};
type JobFields = { id: string; finish?: boolean };
export type KnownJob = { [K in keyof JobInputs]: JobFields & { kind: K; input: JobInputs[K] } }[keyof JobInputs];
export type AppJob = JobFields & { kind: `App.${string}`; input: Json };
export type Job = KnownJob | AppJob;
// A host can retain an unknown kind long enough to answer it with `unsupported`.
export type UnknownJob = JobFields & { kind: string; input: Json };
export interface NormalReply {
  v: typeof APP_HOST_VERSION;
  /** The whole screen. Left out, the screen stays as it is. `replyTreeProblems` checks it. */
  tree?: ComposedNode;
  jobs?: Job[];
  cancel?: string[];
  wakeAt?: Timestamp;
  /** Errands it has finished with. Name one in the reply that holds its last save, or later: its inbox entry goes once every save running by then has landed. */
  errandsDone?: string[];
  focus?: string;
  say?: string;
  /** Whether the brain does something with back on this screen. False to begin with; left out, it stays as it was. */
  canBack?: boolean;
}
export interface UnsupportedVersionReply {
  v: typeof APP_HOST_VERSION;
  unsupportedVersion: number;
}
export type Reply = NormalReply | UnsupportedVersionReply;

type ObjectValue = Record<string, unknown>;
type Check = (value: unknown, path: string, problems: string[]) => void;
const object = (value: unknown): value is ObjectValue =>
  value !== null && typeof value === "object" && !Array.isArray(value) &&
  (Object.getPrototypeOf(value) === Object.prototype || Object.getPrototypeOf(value) === null);
const problem = (problems: string[], path: string, expected: string) => { problems.push(`${path}: ${expected}`); };
const text: Check = (v, p, e) => { if (typeof v !== "string" || !v.trim()) problem(e, p, "expected a non-empty string"); };
const string: Check = (v, p, e) => { if (typeof v !== "string") problem(e, p, "expected a string"); };
const bool: Check = (v, p, e) => { if (typeof v !== "boolean") problem(e, p, "expected a boolean"); };
const time: Check = (v, p, e) => {
  if (typeof v === "bigint") {
    if (v < INT64_MIN || v > INT64_MAX) problem(e, p, "expected a signed 64-bit integer in milliseconds");
  } else if (!Number.isSafeInteger(v)) {
    problem(e, p, "expected an exactly represented integer in milliseconds; parse raw JSON with parseAppHostJson");
  }
};
const positive: Check = (v, p, e) => { if (typeof v !== "number" || !Number.isFinite(v) || v <= 0) problem(e, p, "expected a positive finite number"); };
const count: Check = (v, p, e) => { if (typeof v !== "number" || !Number.isSafeInteger(v) || v <= 0) problem(e, p, "expected a positive safe integer"); };
const oneOf = (...values: readonly unknown[]): Check => (v, p, e) => {
  if (!values.includes(v)) problem(e, p, `expected ${values.map(String).join(" or ")}`);
};
const bytes: Check = (v, p, e) => { if (!(v instanceof Uint8Array)) problem(e, p, "expected bytes"); };
const seed: Check = (v, p, e) => { if (!(v instanceof Uint8Array) || v.length !== 32) problem(e, p, "expected 32 bytes"); };
const array = (check: Check): Check => (v, p, e) => {
  if (!Array.isArray(v)) return problem(e, p, "expected an array");
  v.forEach((item, index) => check(item, `${p}[${index}]`, e));
};
const shape = (required: Record<string, Check>, optional: Record<string, Check> = {}): Check => (v, p, e) => {
  if (!object(v)) return problem(e, p, "expected an object");
  for (const key of Object.keys(v)) if (!Object.hasOwn(required, key) && !Object.hasOwn(optional, key)) problem(e, `${p}.${key}`, "unexpected field");
  for (const [key, check] of Object.entries(required)) {
    if (!Object.hasOwn(v, key)) problem(e, `${p}.${key}`, "required");
    else check(v[key], `${p}.${key}`, e);
  }
  for (const [key, check] of Object.entries(optional)) if (Object.hasOwn(v, key)) check(v[key], `${p}.${key}`, e);
};

// Check values before inspecting them: cycles, non-JSON values and excessively deep input must not reach the walks below.
const jsonWith = (allowsBytes: boolean): Check => (root, path, problems) => {
  const active = new Set<object>();
  const stack: { value: unknown; path: string; depth: number; exit?: boolean }[] = [{ value: root, path, depth: 0 }];
  while (stack.length) {
    const item = stack.pop()!;
    const v = item.value;
    if (item.exit) { active.delete(v as object); continue; }
    if (v === null || typeof v === "string" || typeof v === "boolean" || (allowsBytes && v instanceof Uint8Array)) continue;
    if (typeof v === "bigint") {
      if (v < INT64_MIN || v > INT64_MAX) problem(problems, item.path, "expected a signed 64-bit JSON integer");
      continue;
    }
    if (typeof v === "number" && Number.isFinite(v)) {
      if (Number.isInteger(v) && !Number.isSafeInteger(v)) problem(problems, item.path, "integer lost precision; parse raw JSON with parseAppHostJson");
      continue;
    }
    if ((!object(v) && !Array.isArray(v)) || item.depth > 100) { problem(problems, item.path, "expected JSON with at most 100 levels"); continue; }
    if (active.has(v)) { problem(problems, item.path, "cyclic value"); continue; }
    active.add(v);
    stack.push({ ...item, exit: true });
    if (Array.isArray(v)) {
      for (let i = 0; i < v.length; i++) {
        if (!Object.hasOwn(v, i)) problem(problems, `${item.path}[${i}]`, "missing array value");
        else stack.push({ value: v[i], path: `${item.path}[${i}]`, depth: item.depth + 1 });
      }
    } else {
      for (const [key, value] of Object.entries(v)) stack.push({ value, path: `${item.path}.${key}`, depth: item.depth + 1 });
    }
  }
};

const json = jsonWith(false);
/** What a whole message may hold before anyone knows its shape. The check on each field then says where bytes belong. */
const jsonOrBytes = jsonWith(true);

const jsonObject: Check = (v, p, e) => { if (!object(v)) problem(e, p, "expected an object"); else json(v, p, e); };
/** Without its job, nobody knows what an answer should hold, but bytes can only be all of it or a request's body. */
const answerValue: Check = (v, p, e) => {
  if (v instanceof Uint8Array) return;
  if (object(v) && v.body instanceof Uint8Array) { const { body: _body, ...rest } = v; v = rest; }
  json(v, p, e);
};

const device = shape({ timeZone: text, language: text, network: oneOf("online", "offline"), textSize: positive, reducedMotion: bool });
const envelope = { v: oneOf(APP_HOST_VERSION), now: time };
const changes: Record<string, Check> = {
  link: text, push: json, timeZone: text, language: text, network: oneOf("online", "offline"),
  textSize: positive, reducedMotion: bool,
};
const result: Check = (v, p, e) => {
  if (!object(v)) return problem(e, p, "expected an object");
  if (v.ok === true) shape({ ok: oneOf(true), value: answerValue })(v, p, e);
  else if (v.ok === false) shape({ ok: oneOf(false), error: oneOf(...JOB_ERRORS) })(v, p, e);
  else problem(e, `${p}.ok`, "expected a boolean");
};
const headers: Check = (v, p, e) => {
  if (!object(v)) return problem(e, p, "expected an object");
  for (const [key, value] of Object.entries(v)) { text(key, `${p} key`, e); string(value, `${p}.${key}`, e); }
};
const request: Check = (v, p, e) => {
  shape({ url: text, method: text, headers, retryable: bool }, { body: bytes, idempotencyKey: text })(v, p, e);
  if (object(v) && v.retryable === true && !Object.hasOwn(v, "idempotencyKey")) problem(e, `${p}.idempotencyKey`, "required for a retryable request");
};
const jobInputs: Record<keyof JobInputs, Check> = {
  request,
  "file-read": shape({ path: text }),
  "file-write": shape({ path: text, bytes }),
  "file-delete": shape({ path: text }),
  "setting-read": shape({ key: text }),
  "setting-write": shape({ key: text, value: json }),
  "key-read": shape({ key: text }),
  "key-write": shape({ key: text, bytes }),
  random: shape({ count }),
  action: shape({ name: text, input: json }),
};
const status: Check = (v, p, e) => {
  if (typeof v !== "number" || !Number.isInteger(v) || v < 100 || v > 599) problem(e, p, "expected an HTTP status");
};
const nothing: Check = oneOf(null);
const jobResults: Record<keyof JobResults, Check> = {
  request: shape({ status, headers, body: bytes }),
  "file-read": bytes,
  "file-write": nothing,
  "file-delete": nothing,
  "setting-read": json,
  "setting-write": nothing,
  "key-read": bytes,
  "key-write": nothing,
  random: bytes,
  action: json,
};
const job: Check = (v, p, e) => {
  if (!object(v)) return problem(e, p, "expected an object");
  const input = typeof v.kind === "string" && Object.hasOwn(jobInputs, v.kind) ? jobInputs[v.kind as keyof JobInputs] : json;
  shape({ id: text, kind: text, input }, { finish: bool })(v, p, e);
};
const unique: Check = (v, p, e) => {
  array(text)(v, p, e);
  if (Array.isArray(v) && new Set(v).size !== v.length) problem(e, p, "duplicate id");
};

/** With the originating job, an answer's id and successful value are checked against that job too. */
export function messageProblems(value: unknown, originatingJob?: Job | UnknownJob): string[] {
  const problems: string[] = [];
  jsonOrBytes(value, "$", problems);
  if (problems.length) return problems;
  if (!object(value)) return ["$: expected an object"];
  switch (value.type) {
    case "start": shape({ ...envelope, type: oneOf("start"), capabilities: unique, link: (v, p, e) => { if (v !== null) text(v, p, e); }, seed, device })(value, "$", problems); break;
    case "answer": {
      shape({ ...envelope, type: oneOf("answer"), id: text, result })(value, "$", problems);
      if (originatingJob) {
        if (value.id !== originatingJob.id) problem(problems, "$.id", "does not match the job");
        if (object(value.result) && value.result.ok === false && Object.hasOwn(JOB_ERRORS_BY_KIND, originatingJob.kind) &&
            !(JOB_ERRORS_BY_KIND[originatingJob.kind as keyof JobInputs] as readonly unknown[]).includes(value.result.error)) {
          problem(problems, "$.result.error", "not a failure for this job kind");
        }
        if (object(value.result) && value.result.ok === true && Object.hasOwn(value.result, "value")) {
          const got = value.result.value;
          const check = Object.hasOwn(jobResults, originatingJob.kind) ? jobResults[originatingJob.kind as keyof JobResults] : json;
          check(got, "$.result.value", problems);
          if (originatingJob.kind === "random" && object(originatingJob.input) && got instanceof Uint8Array &&
              typeof originatingJob.input.count === "number" && got.length !== originatingJob.input.count) {
            problem(problems, "$.result.value", "does not match the requested byte count");
          }
        }
      }
      break;
    }
    case "event":
      shape({ ...envelope, type: oneOf("event"), id: text, event: text }, { value: jsonObject, origin: oneOf(...PRESS_ORIGINS) })(value, "$", problems);
      break;
    case "wake": shape({ ...envelope, type: oneOf("wake") })(value, "$", problems); break;
    case "errand": shape({ ...envelope, type: oneOf("errand"), id: text, value: json })(value, "$", problems); break;
    case "life": shape({ ...envelope, type: oneOf("life"), state: oneOf("foreground", "background", "closing") })(value, "$", problems); break;
    case "device": {
      const change = value.change;
      if (change === "back") shape({ ...envelope, type: oneOf("device"), change: oneOf("back") })(value, "$", problems);
      else if (typeof change === "string" && Object.hasOwn(changes, change)) shape({ ...envelope, type: oneOf("device"), change: oneOf(change), value: changes[change]! })(value, "$", problems);
      else problem(problems, "$.change", "unknown device change");
      break;
    }
    default: problem(problems, "$.type", "unknown message type");
  }
  return problems;
}

/**
 * Problems in an untrusted reply, empty when it has a supported shape. It says nothing about `tree`: a screen that fails
 * its check isn't drawn, but the rest of its reply still counts. Give the reply to `replyTreeProblems` for that.
 */
export function replyProblems(value: unknown): string[] {
  const problems: string[] = [];
  if (object(value) && Object.hasOwn(value, "tree") && !Object.hasOwn(value, "unsupportedVersion")) {
    const { tree: _tree, ...rest } = value;
    value = rest;
  }
  jsonOrBytes(value, "$", problems);
  if (problems.length) return problems;
  if (object(value) && Object.hasOwn(value, "unsupportedVersion")) {
    shape({ v: oneOf(APP_HOST_VERSION), unsupportedVersion: count })(value, "$", problems);
    return problems;
  }
  shape({ v: oneOf(APP_HOST_VERSION) }, { jobs: array(job), cancel: unique, wakeAt: time, errandsDone: unique, focus: text, say: text, canBack: bool })(value, "$", problems);
  if (object(value) && Array.isArray(value.jobs)) {
    const ids = value.jobs.filter(object).map((entry) => entry.id).filter((id): id is string => typeof id === "string");
    if (new Set(ids).size !== ids.length) problem(problems, "$.jobs", "duplicate job id");
  }
  return problems;
}

const bigintAt = (value: unknown, path: string): string | undefined => {
  if (typeof value === "bigint") return path;
  if (value === null || typeof value !== "object") return undefined;
  for (const [key, inner] of Object.entries(value)) {
    const found = bigintAt(inner, `${path}/${key}`);
    if (found !== undefined) return found;
  }
  return undefined;
};

/** Why a reply's screen can't be drawn, empty when it can or the reply has none. The last good screen stays when it can't. */
export function replyTreeProblems(catalog: ScreenCatalog, reply: NormalReply): TreeProblem[] {
  if (!object(reply) || !Object.hasOwn(reply, "tree")) return [];
  // parseAppHostJson reads a whole number too large for a plain one as a bigint. No prop holds one, and the walk below can't print it.
  const large = tooNestedAt(reply.tree) === undefined ? bigintAt(reply.tree, "") : undefined;
  if (large !== undefined) return [{ path: large, message: "A screen holds no whole number this large. Fix: send it as text." }];
  return screenTreeProblems(catalog, reply.tree);
}
