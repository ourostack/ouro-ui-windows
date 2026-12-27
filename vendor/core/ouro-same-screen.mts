// Ouro HX's same-screen rule: a native screen reads as its web version. One scripted journey runs on web and on a
// native kit, each kit reads the screen after every step the way its assistive technology reads it, and the two readings
// are compared by meaning: the same nodes, by role and name, with the same states and values, the same focus order and
// reading order, and every node in the same place within BOX_TOLERANCE points. A difference fails unless the journey
// writes it down for that platform: as a convention, which is meant and says why, or as a gap, which names its issue and
// its last day. The rule's page is standard/hx/same-screen.md, the journeys are in standard/hx/journeys/, and
// standard/hx/same-screen.cases.json holds the cases every kit's copy of the comparison passes.
//
// It imports nothing, and ships as dist/hx/ouro-same-screen.mts for kits to vendor or port. Run with Node 22.3 or later, it
// compares two readings and exits 0 when nothing fails, 1 when a difference does, and 2 when the files can't be compared:
//   node ouro-same-screen.mts <journey.json> <web reading.json> <native reading.json> [--today yyyy-mm-dd]

/** The roles a reading uses: a component spec's agent roles (component.schema.json; test/same-screen.test.mts keeps them equal). Each kit maps its platform's roles to these. */
export const SCREEN_ROLES = ["button", "text", "heading", "group", "listitem", "textbox", "image", "progressbar", "status", "checkbox"] as const;

/** The states a reading uses. Each kit maps its platform's states to these and lists every one that holds. */
export const SCREEN_STATES = ["busy", "checked", "disabled", "expanded", "focused", "invalid", "selected"] as const;

/** The platforms whose readings are compared with web's: Ouro HX's native kits (src/hx-claims.mts's HX_PLATFORMS, but web). */
export const NATIVE_PLATFORMS = ["apple", "windows", "android"] as const;

/** The keys a journey's step can press. Tab and Shift+Tab move keyboard focus; the others act on what has it. */
export const JOURNEY_KEYS = ["Tab", "Shift+Tab", "Enter", "Space", "Escape", "ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight"] as const;

/** How far apart, in points, the same edge of a node's box may be on web and on a native kit. */
export const BOX_TOLERANCE = 2;

/** A box's edges, in the order they are compared. */
export const BOX_EDGES = ["left", "top", "right", "bottom"] as const;

/** What can differ, in the order they are compared. `step` is a step only one reading has, and `node` a node only one has. */
export const SCREEN_FIELDS = ["step", "node", "role", "name", "states", "value", "focus", "order", "box"] as const;

export type ScreenField = (typeof SCREEN_FIELDS)[number];
export type BoxEdge = (typeof BOX_EDGES)[number];

/** Frames come back in fractions of a point, so a hundredth of a point past the tolerance is rounding, the slack ouro-ui-apple's target-size test allows (ComponentClaimTests.swift's testEveryControlIs44Points). */
const BOX_SLACK = 0.01;

/** Where a node is, in points from the top-left corner of the journey's screen. */
export interface Box {
  x: number;
  y: number;
  width: number;
  height: number;
}

/** One node of a reading: something assistive technology reaches on the screen. */
export interface ScreenNode {
  /** One of SCREEN_ROLES. */
  role: string;
  /** Its accessible name, compared exactly. */
  name: string;
  /** Each of SCREEN_STATES that holds, compared as a set. */
  states?: readonly string[];
  /** What a text box holds, or how far a progress bar is, compared exactly; an empty value is no value. */
  value?: string;
  /** Its place in the focus order, from 1, when Tab reaches it. */
  focus?: number;
  box: Box;
}

/** A journey's readings, keyed by step id: after each step, the screen's nodes in the order a screen reader reads them. */
export type ScreenSteps = Readonly<Record<string, readonly ScreenNode[]>>;

/** What a kit writes when it runs a journey. */
export interface ScreenReading {
  /** The journey's name and version. */
  journey: string;
  version: string;
  /** web, or one of NATIVE_PLATFORMS. */
  platform: string;
  /** The size it laid the screen out at, in points. */
  screen: { width: number; height: number };
  steps: ScreenSteps;
}

/** A component on a journey's screen: its spec's name, its props and slots, and the events the app handles. */
export interface JourneyComponent {
  component: string;
  props?: Readonly<Record<string, string | number | boolean>>;
  slots?: Readonly<Record<string, readonly JourneyComponent[]>>;
  events?: readonly string[];
}

/** One step of a journey. The first opens the screen and does nothing else; each after it presses a key or a node. */
export interface JourneyStep {
  id: string;
  /** One of JOURNEY_KEYS, pressed where focus is. */
  key?: string;
  /** A node to press with a pointer, found by its role and name. */
  press?: { role: string; name: string };
  /** What a person sees after the step, in a sentence. */
  person: string;
}

/** A difference a platform may have: a convention it keeps on purpose, or a gap it owes a fix for. */
export interface ScreenAllowance {
  /** The step it applies to; every step when there is none. */
  step?: string;
  /** The node it applies to, by its role and name as web reads it, or as the native kit reads a node web doesn't have. A part left out matches any. */
  node?: { role?: string; name?: string };
  /** The field that may differ: any of SCREEN_FIELDS but step. */
  field: ScreenField;
  /** For box: the edges that may differ. Any edge when there are none. */
  edges?: readonly BoxEdge[];
  /** Why, in a sentence. */
  why: string;
  /** A gap's last day, yyyy-mm-dd. From the next day it allows nothing. */
  until?: string;
  /** A gap's issue, where its fix is tracked. */
  issue?: string;
}

/** A platform's written-down differences: its conventions, and its gaps with their last days. */
export interface PlatformAllowances {
  conventions: readonly ScreenAllowance[];
  gaps: readonly ScreenAllowance[];
}

/** A scripted journey through one screen of the sample app: what the screen holds, and what a person does to it. */
export interface Journey {
  name: string;
  /** The version of the screen and the steps; a reading records the version it ran. */
  version: string;
  summary: string;
  /** The size every kit lays the screen out at, in points, and what it holds. */
  screen: { width: number; height: number; content: readonly JourneyComponent[] };
  steps: readonly JourneyStep[];
  /** Each native platform's written-down differences from web. */
  platforms: Readonly<Partial<Record<string, PlatformAllowances>>>;
}

/** One way a native reading differs from web's. */
export interface ScreenDifference {
  step: string;
  field: ScreenField;
  /** The node's place in web's reading of the step, from 0. None for a node only the native kit has. */
  web?: number;
  /** The node's place in the native kit's reading of the step, from 0. None for a node only web has. */
  native?: number;
  /** For box: the edges more than BOX_TOLERANCE apart, in BOX_EDGES's order. */
  edges?: BoxEdge[];
}

/** An allowance, by its place in the platform's conventions or gaps, counted from 0. */
export type AllowanceRef = { convention: number } | { gap: number };

export interface JudgedDifference extends ScreenDifference {
  /** What allows it. A difference with nothing here fails the journey. */
  allowedBy?: AllowanceRef;
  /** A gap that names this difference but whose last day has passed, so it allows nothing. */
  endedGap?: number;
}

export interface SameScreenVerdict {
  /** Every difference, in the order screenDifferences gives them. */
  differences: JudgedDifference[];
  /** The allowances that allowed nothing, conventions first: each is stale, names something that isn't there, or is a gap that has ended. */
  unused: AllowanceRef[];
}

const NO_ALLOWANCES: PlatformAllowances = { conventions: [], gaps: [] };

const own = <T,>(record: Readonly<Record<string, T>>, key: string): T | undefined => (Object.hasOwn(record, key) ? record[key] : undefined);
const stateSet = (node: ScreenNode) => [...new Set(node.states ?? [])].sort();
const sameList = (a: readonly unknown[], b: readonly unknown[]) => a.length === b.length && a.every((x, i) => x === b[i]);
const edgesOf = (b: Box): Record<BoxEdge, number> => ({ left: b.x, top: b.y, right: b.x + b.width, bottom: b.y + b.height });

/** The edges of two boxes more than BOX_TOLERANCE apart, in BOX_EDGES's order. */
export function farEdges(a: Box, b: Box): BoxEdge[] {
  const ea = edgesOf(a);
  const eb = edgesOf(b);
  return BOX_EDGES.filter((e) => Math.abs(ea[e] - eb[e]) > BOX_TOLERANCE + BOX_SLACK);
}

/** The area two boxes share; 0 when they only touch or don't meet. */
function overlap(a: Box, b: Box): number {
  const width = Math.min(a.x + a.width, b.x + b.width) - Math.max(a.x, b.x);
  const height = Math.min(a.y + a.height, b.y + b.height) - Math.max(a.y, b.y);
  return width > 0 && height > 0 ? width * height : 0;
}

/**
 * Which native node is each web node, as web index to native index. First by meaning: the same role and name, the
 * first web node with them to the first native node with them, the second to the second, and so on. Then by place:
 * each web node left, in reading order, to the native node left whose box overlaps its box and that has the same name
 * (so its role differs) or, failing that, the same role (so its name differs); among those, the one with the most area
 * in common, then the first in reading order. A node with neither its role nor its name is never the same node.
 */
export function pairNodes(web: readonly ScreenNode[], native: readonly ScreenNode[]): Map<number, number> {
  const pairs = new Map<number, number>();
  const taken = new Set<number>();
  web.forEach((w, i) => {
    const j = native.findIndex((n, k) => !taken.has(k) && n.role === w.role && n.name === w.name);
    if (j < 0) return;
    pairs.set(i, j);
    taken.add(j);
  });
  web.forEach((w, i) => {
    if (pairs.has(i)) return;
    let best = -1;
    let bestName = false;
    let bestArea = 0;
    native.forEach((n, j) => {
      if (taken.has(j) || (n.name !== w.name && n.role !== w.role)) return;
      const area = overlap(w.box, n.box);
      if (area <= 0) return;
      const sameName = n.name === w.name;
      if (best < 0 || (sameName && !bestName) || (sameName === bestName && area > bestArea)) {
        best = j;
        bestName = sameName;
        bestArea = area;
      }
    });
    if (best < 0) return;
    pairs.set(i, best);
    taken.add(best);
  });
  return pairs;
}

/** Each web index in `order` mapped to the web index before it there, or -1 for the first. */
const before = (order: readonly number[]) => new Map(order.map((w, k) => [w, k > 0 ? order[k - 1]! : -1]));

/**
 * How two readings of a step line up: which native node is each web node, and, for each web node both readings have,
 * the one before it among those nodes, in each reading's order and in each reading's focus order (among the nodes both
 * can focus).
 */
function lineUp(web: readonly ScreenNode[], native: readonly ScreenNode[]) {
  const pairs = pairNodes(web, native);
  const webOf = new Map([...pairs].map(([i, j]) => [j, i]));
  const both = [...pairs.keys()].sort((a, b) => a - b);
  const focusable = both.filter((i) => web[i]!.focus !== undefined && native[pairs.get(i)!]!.focus !== undefined);
  return {
    pairs,
    webOf,
    read: { web: before(both), native: before([...webOf.keys()].sort((a, b) => a - b).map((j) => webOf.get(j)!)) },
    focus: {
      web: before([...focusable].sort((a, b) => web[a]!.focus! - web[b]!.focus!)),
      native: before([...focusable].sort((a, b) => native[pairs.get(a)!]!.focus! - native[pairs.get(b)!]!.focus!)),
    },
  };
}

/**
 * Every way the native kit's reading of one step differs from web's. Each web node, in reading order, gives `node`
 * when the native reading has no node for it, and otherwise each field that differs, in SCREEN_FIELDS's order. Then
 * each native node no web node is paired with gives `node`, in reading order. `focus` and `order` compare a node's
 * neighbour: among the nodes both readings have, the one before it in the focus order (among those both can focus)
 * and in the reading order. So a node one reading adds moves no other node.
 */
export function stepDifferences(web: readonly ScreenNode[], native: readonly ScreenNode[]): Omit<ScreenDifference, "step">[] {
  const { pairs, webOf, read, focus } = lineUp(web, native);
  const out: Omit<ScreenDifference, "step">[] = [];
  web.forEach((w, i) => {
    const j = pairs.get(i);
    if (j === undefined) {
      out.push({ field: "node", web: i });
      return;
    }
    const n = native[j]!;
    const at = { web: i, native: j };
    if (w.role !== n.role) out.push({ field: "role", ...at });
    if (w.name !== n.name) out.push({ field: "name", ...at });
    if (!sameList(stateSet(w), stateSet(n))) out.push({ field: "states", ...at });
    if ((w.value ?? "") !== (n.value ?? "")) out.push({ field: "value", ...at });
    const focuses = w.focus !== undefined;
    if (focuses !== (n.focus !== undefined) || (focuses && focus.web.get(i) !== focus.native.get(i))) out.push({ field: "focus", ...at });
    if (read.web.get(i) !== read.native.get(i)) out.push({ field: "order", ...at });
    const edges = farEdges(w.box, n.box);
    if (edges.length) out.push({ field: "box", ...at, edges });
  });
  native.forEach((_, j) => {
    if (!webOf.has(j)) out.push({ field: "node", native: j });
  });
  return out;
}

/** Every way a native reading differs from web's: step by step in web's order, then any step only the native kit read. */
export function screenDifferences(web: ScreenSteps, native: ScreenSteps): ScreenDifference[] {
  const out: ScreenDifference[] = [];
  for (const step of Object.keys(web)) {
    const here = own(native, step);
    if (!here) out.push({ step, field: "step" });
    else for (const d of stepDifferences(web[step]!, here)) out.push({ step, ...d });
  }
  for (const step of Object.keys(native)) if (!Object.hasOwn(web, step)) out.push({ step, field: "step" });
  return out;
}

/** The node a difference is about: web's, or the native kit's for a node web doesn't have. */
function subject(d: ScreenDifference, web: ScreenSteps, native: ScreenSteps): ScreenNode | undefined {
  if (d.web !== undefined) return own(web, d.step)?.[d.web];
  if (d.native !== undefined) return own(native, d.step)?.[d.native];
  return undefined;
}

function allows(a: ScreenAllowance, d: ScreenDifference, node: ScreenNode | undefined): boolean {
  if (a.field !== d.field || d.field === "step") return false;
  if (a.step !== undefined && a.step !== d.step) return false;
  if (a.node?.role !== undefined && a.node.role !== node?.role) return false;
  if (a.node?.name !== undefined && a.node.name !== node?.name) return false;
  return !a.edges || (d.edges ?? []).every((e) => a.edges!.includes(e));
}

/** Today in UTC, yyyy-mm-dd, the form a gap's last day takes. */
export const utcToday = (): string => new Date().toISOString().slice(0, 10);

/**
 * Every difference, each with the first convention that allows it, or else the first gap that allows it and whose last
 * day isn't past `today`; a difference no allowance allows fails. A gap allows a difference through its last day.
 */
export function compareScreens(web: ScreenSteps, native: ScreenSteps, allow: PlatformAllowances = NO_ALLOWANCES, today: string = utcToday()): SameScreenVerdict {
  const used = { conventions: new Set<number>(), gaps: new Set<number>() };
  const differences = screenDifferences(web, native).map((d): JudgedDifference => {
    const node = subject(d, web, native);
    const convention = allow.conventions.findIndex((a) => allows(a, d, node));
    if (convention >= 0) {
      used.conventions.add(convention);
      return { ...d, allowedBy: { convention } };
    }
    const gap = allow.gaps.findIndex((a) => allows(a, d, node) && today <= (a.until ?? ""));
    if (gap >= 0) {
      used.gaps.add(gap);
      return { ...d, allowedBy: { gap } };
    }
    const ended = allow.gaps.findIndex((a) => allows(a, d, node));
    return ended >= 0 ? { ...d, endedGap: ended } : d;
  });
  const unused: AllowanceRef[] = [
    ...allow.conventions.flatMap((_, convention) => (used.conventions.has(convention) ? [] : [{ convention }])),
    ...allow.gaps.flatMap((_, gap) => (used.gaps.has(gap) ? [] : [{ gap }])),
  ];
  return { differences, unused };
}

const PLATFORM_NAMES: Readonly<Record<string, string>> = { web: "web", apple: "Apple", windows: "Windows", android: "Android" };
const platformName = (platform: string) => own(PLATFORM_NAMES, platform) ?? platform;
const article = (word: string) => (/^[aeiou]/.test(word) ? "an" : "a");
const said = (node: ScreenNode) => `${node.role} ${JSON.stringify(node.name)}`;
const listed = (items: readonly string[]) => `[${items.join(", ")}]`;
const points = (n: number) => String(Math.round(n * 100) / 100);
const place = (b: Box) => `${points(b.width)} × ${points(b.height)} at (${points(b.x)}, ${points(b.y)})`;
const joined = (words: readonly string[]) => (words.length < 2 ? words.join("") : `${words.slice(0, -1).join(", ")} and ${words.at(-1)}`);
const holds = (value: string | undefined) => (value ? JSON.stringify(value) : "nothing");

/** A difference as a sentence a developer reads. A node is named as web reads it, unless only the native kit has it. */
export function describeDifference(d: ScreenDifference, web: ScreenReading, native: ScreenReading): string {
  const kit = platformName(native.platform);
  const step = JSON.stringify(d.step);
  if (d.field === "step") return Object.hasOwn(web.steps, d.step) ? `${kit} has no reading of step ${step}, which web read.` : `${kit} read a step ${step}, which web didn't.`;
  const nodes = { web: own(web.steps, d.step) ?? [], native: own(native.steps, d.step) ?? [] };
  const w = d.web === undefined ? undefined : nodes.web[d.web];
  const n = d.native === undefined ? undefined : nodes.native[d.native];
  if (!n) return `In step ${step}, ${kit} has no ${said(w!)}, which web has, ${place(w!.box)}.`;
  if (!w) return `In step ${step}, ${kit} has ${article(n.role)} ${said(n)}, ${place(n.box)}, which web doesn't have.`;
  const it = `In step ${step}, the ${said(w)}`;
  const edges = d.edges ?? [];
  if (d.field === "role") return `${it} is ${article(n.role)} ${n.role} on ${kit}.`;
  if (d.field === "name") return `${it} is named ${JSON.stringify(n.name)} on ${kit}.`;
  if (d.field === "states") return `${it} reports ${listed(stateSet(w))} on web and ${listed(stateSet(n))} on ${kit}.`;
  if (d.field === "value") return `${it} holds ${holds(w.value)} on web and ${holds(n.value)} on ${kit}.`;
  if (d.field === "box") return `${it} is ${place(w.box)} on web and ${place(n.box)} on ${kit}, so its ${joined(edges)} ${edges.length === 1 ? "edge is" : "edges are"} more than ${BOX_TOLERANCE} points from web's.`;
  const { read, focus } = lineUp(nodes.web, nodes.native);
  const after = (k: number | undefined) => (k === undefined || k < 0 ? "first" : `after the ${said(nodes.web[k]!)}`);
  if (d.field === "order") return `${it} comes ${after(read.web.get(d.web!))} on web and ${after(read.native.get(d.web!))} on ${kit}.`;
  if (w.focus === undefined) return `${it} can't take focus on web, and is number ${n.focus} in ${kit}'s focus order.`;
  if (n.focus === undefined) return `${it} is number ${w.focus} in web's focus order, and can't take focus on ${kit}.`;
  return `${it} comes ${after(focus.web.get(d.web!))} in web's focus order and ${after(focus.native.get(d.web!))} in ${kit}'s.`;
}

/**
 * What fails, as sentences a developer reads: one for each difference no convention or gap allows, with its fix, and
 * the gap that named it when that gap has ended. Empty when the native screen reads as web's, but for what the journey
 * writes down.
 */
export function sameScreenProblems(web: ScreenReading, native: ScreenReading, allow: PlatformAllowances = NO_ALLOWANCES, today: string = utcToday()): string[] {
  const where = `platforms.${native.platform}`;
  return compareScreens(web.steps, native.steps, allow, today)
    .differences.filter((d) => !d.allowedBy)
    .map((d) => {
      const gap = d.endedGap === undefined ? undefined : allow.gaps[d.endedGap];
      const ended = gap ? ` The gap that allowed it ended on ${gap.until} (${gap.issue}).` : "";
      const fix = d.field === "step" ? "Fix: read the screen after every step of the journey, on both." : `Fix: make ${platformName(native.platform)} read as web does, or write the difference down in the journey's ${where}, as a convention with why or a gap with its issue and last day.`;
      return `${describeDifference(d, web, native)}${ended} ${fix}`;
    });
}

// What a well-formed journey and reading hold. The comparison trusts its input, so the CLI checks both first.

const isRecord = (v: unknown): v is Record<string, unknown> => typeof v === "object" && v !== null && !Array.isArray(v);
const isNumber = (v: unknown): v is number => typeof v === "number" && Number.isFinite(v);
const isSentence = (v: unknown): v is string => typeof v === "string" && v.trim().length > 1 && v.trim().endsWith(".");
const isDay = (v: unknown): v is string => typeof v === "string" && /^\d{4}-\d{2}-\d{2}$/.test(v) && !Number.isNaN(Date.parse(`${v}T00:00:00Z`)) && new Date(`${v}T00:00:00Z`).toISOString().startsWith(v);
const ID = /^[a-z][a-z0-9]*(-[a-z0-9]+)*$/;
const includes = (list: readonly string[], v: unknown): v is string => typeof v === "string" && list.includes(v);
const extraKeys = (v: Record<string, unknown>, allowed: readonly string[]) => Object.keys(v).filter((k) => !allowed.includes(k));

function componentProblems(c: unknown, at: string): string[] {
  if (!isRecord(c) || typeof c.component !== "string" || !ID.test(c.component)) return [`${at} isn't a component. Fix: write { component, props, slots, events }, with a spec's name as component.`];
  const problems = extraKeys(c, ["component", "props", "slots", "events"]).map((k) => `${at} has "${k}", which a component doesn't. Fix: remove it.`);
  if (c.props !== undefined && (!isRecord(c.props) || !Object.values(c.props).every((v) => ["string", "number", "boolean"].includes(typeof v)))) problems.push(`${at}'s props aren't an object of strings, numbers and booleans. Fix: give each prop one of those.`);
  if (c.events !== undefined && (!Array.isArray(c.events) || !c.events.every((e) => typeof e === "string"))) problems.push(`${at}'s events aren't a list of event names. Fix: list the spec's events the app handles.`);
  if (c.slots !== undefined) {
    if (!isRecord(c.slots)) problems.push(`${at}'s slots aren't an object. Fix: key each slot's components by the slot's name.`);
    else
      for (const [slot, kids] of Object.entries(c.slots)) {
        if (!Array.isArray(kids)) problems.push(`${at}'s slot "${slot}" isn't a list. Fix: list the components it holds.`);
        else kids.forEach((kid, i) => problems.push(...componentProblems(kid, `${at}.slots.${slot}[${i}]`)));
      }
  }
  return problems;
}

function allowanceProblems(a: unknown, at: string, kind: "convention" | "gap", steps: readonly string[]): string[] {
  if (!isRecord(a)) return [`${at} isn't an object. Fix: write { field, why }, with step and node to narrow it.`];
  const problems = extraKeys(a, kind === "gap" ? ["step", "node", "field", "edges", "why", "until", "issue"] : ["step", "node", "field", "edges", "why"]).map((k) =>
    k === "until" || k === "issue" ? `${at} is a convention with ${k}. Fix: a convention is meant and has no end; make it a gap if it's owed a fix.` : `${at} has "${k}", which an allowance doesn't. Fix: remove it.`,
  );
  if (!includes(SCREEN_FIELDS.filter((f) => f !== "step"), a.field)) problems.push(`${at}'s field is ${JSON.stringify(a.field)}. Fix: one of ${SCREEN_FIELDS.filter((f) => f !== "step").join(", ")}.`);
  if (a.step !== undefined && !includes(steps, a.step)) problems.push(`${at}'s step ${JSON.stringify(a.step)} isn't one of the journey's. Fix: name a step's id, or leave step out for every step.`);
  if (a.node !== undefined) {
    if (!isRecord(a.node) || extraKeys(a.node, ["role", "name"]).length || (a.node.role === undefined && a.node.name === undefined)) problems.push(`${at}'s node isn't { role, name }. Fix: give its role, its name or both, or leave node out for every node.`);
    else {
      if (a.node.role !== undefined && !includes(SCREEN_ROLES, a.node.role)) problems.push(`${at}'s node role ${JSON.stringify(a.node.role)} isn't a role. Fix: one of ${SCREEN_ROLES.join(", ")}.`);
      if (a.node.name !== undefined && typeof a.node.name !== "string") problems.push(`${at}'s node name isn't text. Fix: write the name as the reading has it.`);
    }
  }
  if (a.edges !== undefined && (a.field !== "box" || !Array.isArray(a.edges) || !a.edges.length || !a.edges.every((e) => includes(BOX_EDGES, e)) || new Set(a.edges).size !== a.edges.length))
    problems.push(`${at}'s edges are ${JSON.stringify(a.edges)}. Fix: only a box allowance lists edges, each of ${BOX_EDGES.join(", ")} once.`);
  if (!isSentence(a.why)) problems.push(`${at} doesn't say why. Fix: say why in a sentence.`);
  if (kind === "gap") {
    if (!isDay(a.until)) problems.push(`${at} has no last day. Fix: give until as yyyy-mm-dd, the last day it allows the difference.`);
    if (typeof a.issue !== "string" || !/^https:\/\/\S+$/.test(a.issue)) problems.push(`${at} names no issue. Fix: link the issue that tracks its fix, as an https URL.`);
  }
  return problems;
}

/** Every way a journey is malformed, each with its fix; empty when it is well formed. It doesn't check the screen's components against their specs; core's tests do. */
export function journeyProblems(journey: unknown): string[] {
  if (!isRecord(journey)) return ["The journey isn't a JSON object. Fix: write { name, version, summary, screen, steps, platforms }."];
  const j = journey;
  const problems = extraKeys(j, ["name", "version", "summary", "screen", "steps", "platforms"]).map((k) => `The journey has "${k}", which a journey doesn't. Fix: remove it.`);
  if (typeof j.name !== "string" || !ID.test(j.name)) problems.push(`The journey's name is ${JSON.stringify(j.name)}. Fix: lowercase words joined by hyphens, such as "list".`);
  if (typeof j.version !== "string" || !/^\d+\.\d+\.\d+$/.test(j.version)) problems.push(`The journey's version is ${JSON.stringify(j.version)}. Fix: semver, such as "1.0.0".`);
  if (!isSentence(j.summary)) problems.push("The journey has no summary. Fix: say in a sentence what a person does on the screen.");
  const screen = isRecord(j.screen) ? j.screen : {};
  if (!isNumber(screen.width) || !isNumber(screen.height) || screen.width <= 0 || screen.height <= 0) problems.push("The journey's screen has no size. Fix: give width and height in points.");
  if (!Array.isArray(screen.content) || !screen.content.length) problems.push("The journey's screen holds nothing. Fix: list its components in screen.content, top to bottom.");
  else screen.content.forEach((c, i) => problems.push(...componentProblems(c, `screen.content[${i}]`)));
  const steps = Array.isArray(j.steps) ? j.steps : [];
  if (!steps.length) problems.push("The journey has no steps. Fix: start with a step that opens the screen.");
  const ids: string[] = [];
  steps.forEach((s, i) => {
    const at = `steps[${i}]`;
    if (!isRecord(s)) {
      problems.push(`${at} isn't an object. Fix: write { id, key or press, person }.`);
      return;
    }
    problems.push(...extraKeys(s, ["id", "key", "press", "person"]).map((k) => `${at} has "${k}", which a step doesn't. Fix: remove it.`));
    if (typeof s.id !== "string" || !ID.test(s.id)) problems.push(`${at}'s id is ${JSON.stringify(s.id)}. Fix: lowercase words joined by hyphens, such as "tab-to-first-recipe".`);
    else if (ids.includes(s.id)) problems.push(`${at}'s id "${s.id}" is used twice. Fix: give each step its own id.`);
    else ids.push(s.id);
    const acts = (s.key !== undefined ? 1 : 0) + (s.press !== undefined ? 1 : 0);
    if (i === 0 && acts) problems.push(`${at} opens the screen, so it presses nothing. Fix: move the key or the press to a step of its own.`);
    if (i > 0 && acts !== 1) problems.push(`${at} ${acts ? "presses a key and a node" : "does nothing"}. Fix: give it one key or one press.`);
    if (s.key !== undefined && !includes(JOURNEY_KEYS, s.key)) problems.push(`${at}'s key is ${JSON.stringify(s.key)}. Fix: one of ${JOURNEY_KEYS.join(", ")}.`);
    if (s.press !== undefined && (!isRecord(s.press) || extraKeys(s.press, ["role", "name"]).length || !includes(SCREEN_ROLES, s.press.role) || typeof s.press.name !== "string" || !s.press.name))
      problems.push(`${at}'s press isn't { role, name }. Fix: name the node it presses by a role from SCREEN_ROLES and its name.`);
    if (!isSentence(s.person)) problems.push(`${at} doesn't say what a person sees. Fix: say it in a sentence.`);
  });
  if (!isRecord(j.platforms)) problems.push("The journey has no platforms. Fix: give each native platform { conventions: [], gaps: [] }.");
  else
    for (const [platform, allow] of Object.entries(j.platforms)) {
      if (!includes(NATIVE_PLATFORMS, platform)) problems.push(`platforms.${platform} isn't a native platform. Fix: one of ${NATIVE_PLATFORMS.join(", ")}; web is what each is compared with.`);
      if (!isRecord(allow) || !Array.isArray(allow.conventions) || !Array.isArray(allow.gaps) || extraKeys(allow, ["conventions", "gaps"]).length) {
        problems.push(`platforms.${platform} isn't { conventions, gaps }. Fix: give both lists, empty when there are none.`);
        continue;
      }
      allow.conventions.forEach((a, i) => problems.push(...allowanceProblems(a, `platforms.${platform}.conventions[${i}]`, "convention", ids)));
      allow.gaps.forEach((a, i) => problems.push(...allowanceProblems(a, `platforms.${platform}.gaps[${i}]`, "gap", ids)));
    }
  return problems;
}

function nodeProblems(node: unknown, at: string): string[] {
  if (!isRecord(node)) return [`${at} isn't an object. Fix: write { role, name, states, value, focus, box }.`];
  const problems = extraKeys(node, ["role", "name", "states", "value", "focus", "box"]).map((k) =>
    k === "children" ? `${at} has children. Fix: a reading is flat; list each node after the one before it in reading order.` : `${at} has "${k}", which a node doesn't. Fix: remove it.`,
  );
  if (!includes(SCREEN_ROLES, node.role)) problems.push(`${at}'s role is ${JSON.stringify(node.role)}. Fix: map the platform's role to one of ${SCREEN_ROLES.join(", ")}.`);
  if (typeof node.name !== "string") problems.push(`${at} has no name. Fix: write its accessible name, or "" when it has none.`);
  if (node.states !== undefined && (!Array.isArray(node.states) || !node.states.every((s) => includes(SCREEN_STATES, s)) || new Set(node.states).size !== node.states.length))
    problems.push(`${at}'s states are ${JSON.stringify(node.states)}. Fix: list each that holds once, from ${SCREEN_STATES.join(", ")}.`);
  if (node.value !== undefined && typeof node.value !== "string") problems.push(`${at}'s value isn't text. Fix: write it as text, as assistive technology reads it.`);
  if (node.focus !== undefined && (!Number.isInteger(node.focus) || (node.focus as number) < 1)) problems.push(`${at}'s focus is ${JSON.stringify(node.focus)}. Fix: its place in the focus order, from 1, or no focus when Tab can't reach it.`);
  const box = node.box;
  if (!isRecord(box) || !isNumber(box.x) || !isNumber(box.y) || !isNumber(box.width) || !isNumber(box.height) || box.width < 0 || box.height < 0 || extraKeys(box, ["x", "y", "width", "height"]).length)
    problems.push(`${at}'s box isn't { x, y, width, height }. Fix: give its frame in points from the screen's top-left corner, with no negative size.`);
  return problems;
}

/** Every way a kit's reading of a journey is malformed, each with its fix; empty when it can be compared. */
export function readingProblems(journey: Journey, reading: unknown): string[] {
  if (!isRecord(reading)) return ["The reading isn't a JSON object. Fix: write { journey, version, platform, screen, steps }."];
  const r = reading;
  const problems = extraKeys(r, ["journey", "version", "platform", "screen", "steps"]).map((k) => `The reading has "${k}", which a reading doesn't. Fix: remove it.`);
  if (r.journey !== journey.name) problems.push(`The reading is of the journey ${JSON.stringify(r.journey)}, not "${journey.name}". Fix: compare readings of one journey.`);
  else if (r.version !== journey.version) problems.push(`The reading ran version ${JSON.stringify(r.version)} of the journey, which is now ${journey.version}. Fix: run the journey again and write its reading.`);
  if (!includes(["web", ...NATIVE_PLATFORMS], r.platform)) problems.push(`The reading's platform is ${JSON.stringify(r.platform)}. Fix: one of web, ${NATIVE_PLATFORMS.join(", ")}.`);
  const screen = r.screen;
  if (!isRecord(screen) || !isNumber(screen.width) || !isNumber(screen.height)) problems.push("The reading has no screen size. Fix: write screen: { width, height }, in points.");
  else if (Math.abs(screen.width - journey.screen.width) > BOX_TOLERANCE + BOX_SLACK || Math.abs(screen.height - journey.screen.height) > BOX_TOLERANCE + BOX_SLACK)
    problems.push(`The reading's screen is ${points(screen.width)} × ${points(screen.height)}, and the journey's is ${journey.screen.width} × ${journey.screen.height}. Fix: lay the screen out at the journey's size.`);
  if (!isRecord(r.steps)) return [...problems, "The reading has no steps. Fix: key each step's nodes by the step's id."];
  const ids = journey.steps.map((s) => s.id);
  const read = Object.keys(r.steps);
  if (!sameList(read, ids)) problems.push(`The reading's steps are ${read.join(", ") || "none"}, and the journey's are ${ids.join(", ")}. Fix: read the screen after every step, in the journey's order, keyed by the step's id.`);
  for (const id of read) {
    const nodes = r.steps[id];
    if (!Array.isArray(nodes)) {
      problems.push(`Step "${id}" isn't a list of nodes. Fix: list the screen's nodes in the order a screen reader reads them.`);
      continue;
    }
    nodes.forEach((node, i) => problems.push(...nodeProblems(node, `Step "${id}", node ${i}`)));
    const focus = nodes.flatMap((n) => (isRecord(n) && Number.isInteger(n.focus) ? [n.focus as number] : [])).sort((a, b) => a - b);
    if (!focus.every((f, k) => f === k + 1)) problems.push(`Step "${id}"'s focus order is ${listed(focus.map(String))}. Fix: number the stops Tab reaches 1, 2, 3 and on, each once.`);
    if (nodes.filter((n) => isRecord(n) && Array.isArray(n.states) && n.states.includes("focused")).length > 1) problems.push(`Step "${id}" has more than one focused node. Fix: mark only the node that has keyboard focus.`);
  }
  return problems;
}

/** The CLI: compares a native reading with web's, as the header says. */
function main(args: readonly string[]): number {
  const usage = "Usage: node ouro-same-screen.mts <journey.json> <web reading.json> <native reading.json> [--today yyyy-mm-dd]";
  const files: string[] = [];
  let today = utcToday();
  for (let i = 0; i < args.length; i++) {
    if (args[i] === "--today") today = args[++i] ?? "";
    else files.push(args[i]!);
  }
  if (files.length !== 3 || !isDay(today)) {
    console.error(`${usage}\nFix: pass the journey, web's reading and the native kit's reading${isDay(today) ? "" : ", and --today as yyyy-mm-dd"}.`);
    return 2;
  }
  // Node's file system without an import, so the module still imports nothing.
  const { readFileSync } = process.getBuiltinModule("node:fs");
  const parsed: unknown[] = [];
  for (const file of files) {
    try {
      parsed.push(JSON.parse(readFileSync(file, "utf8")));
    } catch (error) {
      console.error(`${file}: ${(error as Error).message}. Fix: pass a JSON file.`);
      return 2;
    }
  }
  const [journeyFile, webFile, nativeFile] = files as [string, string, string];
  const bad = journeyProblems(parsed[0]).map((p) => `${journeyFile}: ${p}`);
  if (!bad.length) {
    const journey = parsed[0] as Journey;
    bad.push(...readingProblems(journey, parsed[1]).map((p) => `${webFile}: ${p}`), ...readingProblems(journey, parsed[2]).map((p) => `${nativeFile}: ${p}`));
    const platforms = [(parsed[1] as ScreenReading).platform, (parsed[2] as ScreenReading).platform];
    if (platforms[0] !== "web") bad.push(`${webFile}: it is ${JSON.stringify(platforms[0])}'s reading. Fix: pass web's reading second.`);
    if (!includes(NATIVE_PLATFORMS, platforms[1])) bad.push(`${nativeFile}: it is ${JSON.stringify(platforms[1])}'s reading. Fix: pass a native kit's reading third.`);
  }
  if (bad.length) {
    for (const p of bad) console.error(p);
    return 2;
  }
  const journey = parsed[0] as Journey;
  const [web, native] = [parsed[1] as ScreenReading, parsed[2] as ScreenReading];
  const allow = own(journey.platforms, native.platform) ?? NO_ALLOWANCES;
  const verdict = compareScreens(web.steps, native.steps, allow, today);
  const kit = platformName(native.platform);
  const count = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;
  const fails = verdict.differences.filter((d) => !d.allowedBy).length;
  const conventions = verdict.differences.filter((d) => d.allowedBy && "convention" in d.allowedBy).length;
  const gaps = verdict.differences.length - fails - conventions;
  console.log(`The ${journey.name} journey on ${kit}, against web: ${count(fails, "difference fails", "differences fail")}, ${count(conventions, "is a convention", "are conventions")}, and ${count(gaps, "is a gap", "are gaps")}.`);
  for (const p of sameScreenProblems(web, native, allow, today)) console.log(`Fails: ${p}`);
  for (const d of verdict.differences) {
    if (!d.allowedBy) continue;
    const a = "convention" in d.allowedBy ? allow.conventions[d.allowedBy.convention]! : allow.gaps[d.allowedBy.gap]!;
    console.log(`${"convention" in d.allowedBy ? "Convention" : `Gap until ${a.until}`}: ${describeDifference(d, web, native)} ${a.why}`);
  }
  for (const u of verdict.unused) {
    const where = `platforms.${native.platform}.${"convention" in u ? `conventions[${u.convention}]` : `gaps[${u.gap}]`}`;
    const gap = "gap" in u ? allow.gaps[u.gap]! : undefined;
    if (gap && today > (gap.until ?? "")) console.log(`Ended: ${where}'s last day was ${gap.until}. Fix: remove it, and fix what it allowed (${gap.issue}).`);
    else console.log(`Unused: ${where} allowed nothing. Fix: remove it, or correct the step, node or field it names.`);
  }
  return fails ? 1 : 0;
}

if (typeof process !== "undefined" && (import.meta.main ?? process.argv[1] === import.meta.filename)) process.exitCode = main(process.argv.slice(2));
