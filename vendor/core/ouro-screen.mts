export const SCREEN_VERSION = 0;

// Ouro's screen parts: what an app's own code may put on its own screen, and what each part tells the app a person did.
// SCREEN_VERSION above is 0 while this is a preview: it can change without notice until an app has shipped with it on
// iPhone, Android and the web. Decision: docs/decisions/2026-12-29-screen-components.md.
//
// Every name here has a dot: `Screen.` for Ouro's, `App.` for an app's own. No agent's catalog may hold one
// (`agentCatalogProblems` in composed.mts), so an agent's card can never draw a part of the app around it.
//
// It imports only composed.mts. Apps vendor it from a release as `ouro-screen.mts`, beside `ouro-composed.mts`.

import { COMPONENTS, INPUT_COMPONENTS, isObj, localComponentProblems, nameFault, own, PRESS_ORIGINS, tooNestedAt, validateTree, type ComponentSpec, type ComposedNode, type PressOrigin, type TreeProblem } from "./ouro-composed.mts";

// ---------------------------------------------------------------------------------------------------------------
// The parts
// ---------------------------------------------------------------------------------------------------------------

/** One field an event sends with it. */
export interface ScreenEventField {
  description: string;
  type: "string" | "strings" | "boolean" | "number";
  /** Its text names something on the screen now: "children" for the ids of the part's own children, or one of the part's `strings` props. */
  names?: string;
  /** With `names`, for `strings`: every one of them exactly once, as a new order is. */
  all?: boolean;
}

export interface ScreenEvent {
  description: string;
  /** Every field it sends, all of them each time. Left out, it sends none. */
  value?: Readonly<Record<string, ScreenEventField>>;
}

export interface ScreenPart extends ComponentSpec {
  /** What a person can do to it, by name. Left out, it only shows things. */
  events?: Readonly<Record<string, ScreenEvent>>;
  /** The `string` prop a screen reader speaks for it, unless the node has an `@label`. A part with events, or that covers, has one. */
  namedBy?: string;
  /** While it is in the tree, everything outside it is behind it, as behind a sheet. The last one in the tree is on top. */
  covers?: boolean;
  /** What a person does to it, or to anything in it, counts only while it is just as they saw it, as for a confirm question. A node's own `exact` prop asks for the same. */
  exact?: boolean;
}

/** Ouro's own screen parts. One joins when web, Apple and Android all draw it; until then it is a preview. */
export const SCREEN_COMPONENTS: Readonly<Record<string, ScreenPart>> = Object.freeze({
  "Screen.Button": {
    description: "A control a person presses to do one thing, such as Add to list or Send.",
    namedBy: "label",
    props: {
      label: { description: "The words on it, which are also its spoken name.", required: true, type: { kind: "string" } },
      tone: { description: "The colour role, from the theme.", type: { kind: "enum", values: ["primary", "secondary", "destructive", "success", "warning"], default: "primary" } },
      variant: { description: "Visual weight: solid fills with the tone, soft tints, outline draws the edge, plain draws text only.", type: { kind: "enum", values: ["solid", "soft", "outline", "plain"], default: "solid" } },
      size: { description: "Height. Every size keeps a 44-point target on touch.", type: { kind: "enum", values: ["sm", "md", "lg"], default: "md" } },
      disabled: { description: "Can't be pressed, and says so to assistive technology.", type: { kind: "boolean", default: false } },
      busy: { description: "What it started is still running: it keeps its width and can't be pressed again.", type: { kind: "boolean", default: false } },
      exact: { description: "A press counts only if the button hasn't changed since the person pressed it, such as Delete 3 photos.", type: { kind: "boolean", default: false } },
    },
    events: { press: { description: "A person pressed it." } },
  },
});

/** Why an app's own screen parts can't join its screens, or an empty list when they can. */
export function screenPartProblems(parts: unknown): string[] {
  if (!isObj(parts)) return ["parts is an object of { name: spec }."];
  const problems: string[] = [];
  for (const [name, spec] of Object.entries(parts)) {
    const at = `component ${name}`;
    if (!/^App\.[A-Z][A-Za-z0-9]*$/.test(name)) problems.push(`${at}: a screen part of your own is named App. and then a capital letter, letters and digits, such as App.Wheel.`);
    // The same rules an app's own card components follow, for everything but the name.
    problems.push(...localComponentProblems({ AppPart: spec }).map((p) => p.replace("component AppPart", at)));
    if (!isObj(spec) || !isObj(spec.props)) continue;
    // A misspelt `covers` or `exact` would switch a safeguard off without a word.
    const unknown = (o: Record<string, unknown>, known: string[], where: string): void => {
      for (const k of Object.keys(o)) if (!known.includes(k)) problems.push(`${where} has no ${k}; it holds ${known.join(", ")}.`);
    };
    unknown(spec, ["description", "props", "events", "namedBy", "covers", "exact"], at);
    for (const key of ["disabled", "exact"]) {
      const prop = own(spec.props, key);
      const type = isObj(prop) && isObj(prop.type) ? prop.type : undefined;
      if (prop !== undefined && !(type?.kind === "boolean" && type.default === false)) problems.push(`${at}: prop ${key} is a boolean that is false when left out, because an event's check reads it.`);
    }
    const props = spec.props;
    const kindOf = (key: unknown): unknown => {
      const prop = typeof key === "string" ? own(props, key) : undefined;
      return isObj(prop) && isObj(prop.type) ? prop.type.kind : undefined;
    };
    for (const flag of ["covers", "exact"]) if (spec[flag] !== undefined && typeof spec[flag] !== "boolean") problems.push(`${at}: ${flag} is true or false.`);
    if (spec.namedBy !== undefined && kindOf(spec.namedBy) !== "string") problems.push(`${at}: namedBy is one of its string props.`);
    if (spec.namedBy === undefined && spec.covers === true) problems.push(`${at}: it covers the screen, so namedBy says which prop a screen reader speaks.`);
    if (spec.events === undefined) continue;
    if (!isObj(spec.events)) {
      problems.push(`${at}: events is an object of { name: { description, value? } }.`);
      continue;
    }
    if (spec.namedBy === undefined && spec.covers !== true && Object.keys(spec.events).length) problems.push(`${at}: a person can use it, so namedBy says which prop a screen reader speaks.`);
    for (const [event, e] of Object.entries(spec.events)) {
      const there = `${at}: event ${event}`;
      if (isObj(e)) unknown(e, ["description", "value"], there);
      if (!/^[a-z][a-zA-Z]*$/.test(event) || event in Object.prototype) problems.push(`${there} starts with a lower-case letter, holds letters, and isn't a built-in such as constructor or toString.`);
      if (!isObj(e) || typeof e.description !== "string" || !e.description) problems.push(`${there} is { description, value? }.`);
      else if (e.value !== undefined && (!isObj(e.value) || !Object.keys(e.value).length)) problems.push(`${there}'s value is an object of { field: { description, type } }; leave it out when it sends nothing.`);
      else for (const [key, f] of Object.entries(e.value ?? {})) {
        const field = `${there}'s ${key}`;
        if (isObj(f)) unknown(f, ["description", "type", "names", "all"], field);
        if (!/^[a-z][a-zA-Z]*$/.test(key) || key in Object.prototype) problems.push(`${field} starts with a lower-case letter, holds letters, and isn't a built-in such as constructor or toString.`);
        if (event === "change" && key === "edit" && isObj(f) && f.type !== "number") problems.push(`${field} is a number: a change with an edit is what a person typed.`);
        if (!isObj(f) || typeof f.description !== "string" || !f.description || !["string", "strings", "boolean", "number"].includes(f.type as string)) problems.push(`${field} is { description, type }, and its type is string, strings, boolean or number.`);
        else {
          if (f.names !== undefined && !((f.type === "string" || f.type === "strings") && kindOf(f.names) === (f.names === "children" ? "children" : "strings"))) problems.push(`${field} names children or one of its strings props, and is text or a list of text.`);
          if (f.all !== undefined && (typeof f.all !== "boolean" || (f.all && (f.type !== "strings" || f.names === undefined)))) problems.push(`${field} can say all only for a list of text with names.`);
        }
      }
    }
  }
  return problems;
}

/** What a renderer needs to draw an app's own screens. It isn't a `Catalog`, so nothing that takes an agent's catalog takes it. */
export interface ScreenCatalog {
  screen: typeof SCREEN_VERSION;
  components: Readonly<Record<string, ScreenPart>>;
}

/**
 * HX's components that only show things, Ouro's screen parts, and the app's own `parts`. TextField, Checkbox and Select
 * write to a card's data, which a screen doesn't have. It throws, naming every problem, when a part is wrong.
 */
export function screenCatalog(parts: Readonly<Record<string, ScreenPart>> = {}): ScreenCatalog {
  const problems = screenPartProblems(parts);
  if (problems.length) throw new Error(problems.join(" "));
  const shown = Object.entries(COMPONENTS).filter(([name]) => !INPUT_COMPONENTS.includes(name));
  return { screen: SCREEN_VERSION, components: Object.freeze({ ...Object.fromEntries(shown), ...SCREEN_COMPONENTS, ...parts }) };
}

// ---------------------------------------------------------------------------------------------------------------
// The tree
// ---------------------------------------------------------------------------------------------------------------

/**
 * Every problem in a screen's tree: what `validateTree` finds, an id used twice, and a part without a well-formed name.
 * An empty list means it renders.
 */
export function screenTreeProblems(catalog: ScreenCatalog, tree: unknown): TreeProblem[] {
  // A screen has no actions: a press goes to the app's own code as an event.
  const problems = validateTree({ catalogId: "screen", components: catalog.components, actions: {} }, tree);
  // validateTree has said so; the walk below would exhaust the stack.
  if (tooNestedAt(tree) !== undefined) return problems;
  const seen = new Set<string>();
  const visit = (n: unknown, at: string): void => {
    // validateTree has said what is wrong with one that isn't a node.
    if (!isObj(n) || typeof n.id !== "string" || typeof n.component !== "string" || !isObj(n.props) || !Array.isArray(n.children)) return;
    if (seen.has(n.id)) problems.push({ path: `${at}/id`, message: `${JSON.stringify(n.id)} is another node's id. Fix: give each its own, and never one that meant something else.` });
    seen.add(n.id);
    const part = own(catalog.components, n.component);
    if (part?.namedBy !== undefined) {
      const words = own(n.props, part.namedBy);
      const label = own(n.props, "@label");
      if (typeof label === "string") {
        // validateTree has checked the label itself. What it can't know is which words this part shows.
        const fault = n.component.startsWith("Screen.") && typeof words === "string" && nameFault(label) === undefined ? nameFault(label, words) : undefined;
        if (fault) problems.push({ path: `${at}/props/@label`, message: `@label ${fault}` });
      } else if (typeof words === "string") {
        const fault = nameFault(words);
        if (fault) problems.push({ path: `${at}/props/${part.namedBy}`, message: `${part.namedBy} ${fault}` });
      } else if (words === undefined && !part.props[part.namedBy]!.required) problems.push({ path: `${at}/props/${part.namedBy}`, message: `${n.component} needs ${part.namedBy} or an @label: a screen reader speaks it.` });
    }
    // An event names one of these, so each is there once, as a child's id is.
    for (const e of Object.values(part?.events ?? {})) for (const f of Object.values(e.value ?? {})) {
      const list = f.names === undefined || f.names === "children" ? undefined : own(n.props, f.names);
      if (Array.isArray(list) && new Set(list).size !== list.length && !problems.some((p) => p.path === `${at}/props/${f.names}`)) problems.push({ path: `${at}/props/${f.names}`, message: `${f.names} holds the same id twice. Fix: give each its own.` });
    }
    n.children.forEach((c, i) => visit(c, `${at}/children/${i}`));
  };
  visit(tree, "");
  return problems;
}

// ---------------------------------------------------------------------------------------------------------------
// The events
// ---------------------------------------------------------------------------------------------------------------

/** What a kit tells the app a person did. */
export interface ScreenEventMessage {
  /** The node's id. */
  id: string;
  event: string;
  value?: Readonly<Record<string, string | readonly string[] | boolean | number>>;
  /** How it arrived, for the app's record only. A program can send any of them, so it proves nothing. */
  origin?: PressOrigin;
}

/** A node's children that are nodes, so a tree nobody checked can't throw. */
const nodesIn = (n: ComposedNode): ComposedNode[] => n.children.filter(isNode);
const isNode = (n: unknown): n is ComposedNode => isObj(n) && typeof n.id === "string" && typeof n.component === "string" && isObj(n.props) && Array.isArray(n.children);

/** The nodes from the root to the one with this id, itself last; empty when it isn't there. */
function pathTo(node: ComposedNode, id: string): ComposedNode[] {
  if (node.id === id) return [node];
  for (const c of nodesIn(node)) {
    const rest = pathTo(c, id);
    if (rest.length) return [node, ...rest];
  }
  return [];
}

/** The covering part on top: the last one in the tree, as the last drawn is above the rest. */
function topCover(catalog: ScreenCatalog, node: ComposedNode): ComposedNode | undefined {
  for (const c of nodesIn(node).reverse()) {
    const found = topCover(catalog, c);
    if (found) return found;
  }
  return own(catalog.components, node.component)?.covers ? node : undefined;
}

/** Whether two JSON values are the same, whatever order their keys are in. */
function same(a: unknown, b: unknown): boolean {
  if (a === b) return true;
  if (Array.isArray(a) && Array.isArray(b)) return a.length === b.length && a.every((v, i) => same(v, b[i]));
  if (!isObj(a) || !isObj(b)) return false;
  const keys = Object.keys(a);
  return keys.length === Object.keys(b).length && keys.every((k) => Object.hasOwn(b, k) && same(a[k], b[k]));
}

/** Whether an event is what a person typed: a `change` that sends the number of its edit. */
const isTyping = (part: ScreenPart | undefined, event: string): boolean => event === "change" && own(own(part?.events ?? {}, event)?.value ?? {}, "edit") !== undefined;

/**
 * Whether two nodes are the same to the person who acted. In a field they type in, `text` may differ when `edit` does
 * too: that is the app answering what they typed just before they pressed.
 */
function sameToThem(catalog: ScreenCatalog, a: ComposedNode, b: ComposedNode): boolean {
  if (a.id !== b.id || a.component !== b.component || a.children.length !== b.children.length) return false;
  const typed = isTyping(own(catalog.components, a.component), "change") && !same(a.props.edit, b.props.edit);
  const props = (n: ComposedNode) => (typed ? { ...n.props, text: null, edit: null } : n.props);
  const others = nodesIn(b);
  return same(props(a), props(b)) && nodesIn(a).every((c, i) => others[i] !== undefined && sameToThem(catalog, c, others[i]));
}

/** Why a field's value is wrong for this node, or undefined. */
function fieldFault(field: ScreenEventField, node: ComposedNode, v: unknown): string | undefined {
  const texts = field.type === "string" ? [v] : v;
  if (field.type === "boolean") return typeof v === "boolean" ? undefined : "is true or false.";
  if (field.type === "number") return typeof v === "number" && Number.isFinite(v) ? undefined : "is a finite number.";
  if (!Array.isArray(texts) || !texts.every((t) => typeof t === "string")) return field.type === "string" ? "is text." : "is a list of text.";
  if (field.names === undefined) return undefined;
  const given = field.names === "children" ? nodesIn(node).map((c) => c.id) : own(node.props, field.names);
  const now = Array.isArray(given) ? given : [];
  const gone = texts.find((t) => !now.includes(t));
  if (gone !== undefined) return `names ${JSON.stringify(gone)}, which isn't there now.`;
  if (field.all && (texts.length !== now.length || new Set(texts).size !== texts.length)) return "holds each one that is there now, once.";
  return undefined;
}

/**
 * Why an event doesn't count, or an empty list when it does. `tree` is the newest one that passed `screenTreeProblems`,
 * read when the event's turn comes, after the app answered the one before. `drawn` is the tree that was on the screen
 * when the person acted, just as the app sent it; often it's the same one.
 *
 * What is `exact` holds everything inside it: a button in a question counts only while the whole question is as it was.
 *
 * What a person typed (a `change` that sends its `edit`) counts in a field that is disabled, covered or changed by now,
 * because they typed it before. For the last one from a field that has gone, pass the last tree that held it as both.
 */
export function screenEventProblems(catalog: ScreenCatalog, tree: ComposedNode, event: unknown, drawn: ComposedNode): TreeProblem[] {
  const no = (path: string, message: string): TreeProblem[] => [{ path, message }];
  for (const t of [tree, drawn]) if (!isNode(t) || tooNestedAt(t) !== undefined) return no("", "The newest screen and the one the person acted on are both trees that passed their check.");
  if (!isObj(event) || typeof event.id !== "string" || typeof event.event !== "string") return no("", "An event is { id, event, value?, origin? }.");
  const extra = Object.keys(event).find((k) => !["id", "event", "value", "origin"].includes(k));
  if (extra !== undefined) return no(`/${extra}`, `An event has no ${extra}.`);
  if (event.origin !== undefined && !(PRESS_ORIGINS as readonly unknown[]).includes(event.origin)) return no("/origin", `origin is one of ${PRESS_ORIGINS.join(", ")}.`);
  const path = pathTo(tree, event.id);
  const node = path.at(-1);
  if (!node) return no("/id", `${JSON.stringify(event.id)} is no longer on the screen.`);
  const part = own(catalog.components, node.component);
  const declared = own(part?.events ?? {}, event.event);
  if (!declared) return no("/event", `${node.component} has no event ${JSON.stringify(event.event)}.`);
  const fields = declared.value ?? {};

  if (!isTyping(part, event.event)) {
    if (node.props.disabled === true) return no("/id", `${JSON.stringify(event.id)} is disabled.`);
    if (node.component === "Screen.Button" && node.props.busy === true) return no("/id", `${JSON.stringify(event.id)} is busy.`);
    const cover = topCover(catalog, tree);
    if (cover && !path.includes(cover)) return no("/id", `${JSON.stringify(event.id)} is behind ${JSON.stringify(cover.id)}.`);
    const isExact = (n: ComposedNode): boolean => own(catalog.components, n.component)?.exact === true || n.props.exact === true;
    const before = pathTo(drawn, event.id);
    if (before.at(-1)?.component !== node.component) return no("/id", `${JSON.stringify(event.id)} wasn't on the screen the person acted on.`);
    // The outermost one, in either tree: it holds any other.
    const now = path.find(isExact);
    const then = before.find(isExact);
    if ((now || then) && !(now && then && sameToThem(catalog, now, then))) return no("/id", `${JSON.stringify((now ?? then)!.id)} changed after the person acted.`);
  }

  const value = event.value === undefined ? {} : event.value;
  if (!isObj(value)) return no("/value", "value is an object of the event's fields.");
  const stray = Object.keys(value).find((k) => own(fields, k) === undefined);
  if (stray !== undefined) return no(`/value/${stray}`, `${event.event} has no ${stray}.`);
  for (const [key, field] of Object.entries(fields)) {
    const fault = fieldFault(field, node, own(value, key));
    if (fault) return no(`/value/${key}`, `${key} ${fault}`);
  }
  return [];
}
