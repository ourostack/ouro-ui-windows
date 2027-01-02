export const COMPOSED_VERSION = "1";

// COMPOSED_VERSION above is the version of Ouro's composed-UI tree. (No comment goes before the first statement:
// shadcn's CLI drops it when web's registry installs this file.)
//
// Ouro's own composed UI: what an agent may put on a person's screen, independent of the format it arrived in. It holds
// the component specs, the action and consent rules for a composed button, the tree every renderer draws, the
// validator for that tree, and what a press sends. Decision: docs/decisions/2026-11-14-composed-ui-own-tree.md.
//
// Formats are adapters at the edge. A2UI (src/a2ui.mts) turns a message stream into this tree, and MCP Apps
// (src/mcp-app.mts) carries a tree, or an A2UI stream, to a host. A renderer draws the tree and nothing else, so adding or
// dropping a format costs one adapter, never a renderer or a catalog.
//
// It imports nothing, so it runs in a browser, a server or a test as it is. Apps vendor it from a release as
// `ouro-composed.mts`, beside each adapter they use.

export type Json = null | boolean | number | string | Json[] | { [k: string]: Json };
export type Obj = { [k: string]: Json };

// ---------------------------------------------------------------------------------------------------------------
// The components
// ---------------------------------------------------------------------------------------------------------------

/** A prop's kind: what the validator checks and what the resolver produces. */
export type PropKind =
  | { kind: "string" } // DynamicString
  | { kind: "strings" } // DynamicStringList
  | { kind: "children" } // ChildList
  | { kind: "enum"; values: readonly string[]; default: string }
  | { kind: "boolean"; default: boolean } // DynamicBoolean
  | { kind: "level"; default: number } // integer 1 to 3
  | { kind: "terms" } // [{ term, detail }] or a binding to one
  | { kind: "action" } // ActionButton.action
  | { kind: "input" } // ActionButton.input
  | { kind: "path" }; // DataBinding: where a field writes the person's answer, a JSON pointer

export interface Prop {
  description: string;
  required?: boolean;
  type: PropKind;
}

export interface ComponentSpec {
  /** For an agent: what it is and when to use it. One line. */
  description: string;
  props: Readonly<Record<string, Prop>>;
}

const TONES = ["neutral", "info", "success", "warning", "danger"] as const;

/**
 * Ouro HX's catalog components, named as on web. A component joins only when web and Apple both render it and a
 * conformance case covers it. `ActionButton` joins an app's catalog, with the app's actions.
 */
export const COMPONENTS: Readonly<Record<string, ComponentSpec>> = Object.freeze({
  Card: {
    description: "A raised surface that groups one thing's content; its children stack vertically, as in a vertical Stack. Padding is 24 points and the corner is the theme's xl step, 1.4 times its scaled radius (card.spec.json).",
    props: { children: { description: "What the card holds, top to bottom.", required: true, type: { kind: "children" } } },
  },
  Stack: {
    description: "Lays children out in a column or a row with HX spacing. In a column, children keep their own width from the leading edge, and cards, images, alerts, fields and separators fill it. In a row, children keep their own size, centred on their line.",
    props: {
      children: { description: "What the stack holds, in order.", required: true, type: { kind: "children" } },
      direction: { description: "vertical stacks top to bottom; horizontal lays out a row that wraps.", type: { kind: "enum", values: ["vertical", "horizontal"], default: "vertical" } },
      gap: { description: "Space between children, from HX's spacing scale.", type: { kind: "enum", values: ["none", "small", "medium", "large"], default: "medium" } },
    },
  },
  Heading: {
    description: "A title. Level 1 is a card's or page's title, 2 a section, 3 a subsection. Their base font sizes are 30, 24 and 20 points, in the theme's heading font at semibold; they follow the person's text-size setting (standard/hx/composed-appearance.md).",
    props: {
      text: { description: "The heading's words.", required: true, type: { kind: "string" } },
      level: { description: "1, 2 or 3.", type: { kind: "level", default: 2 } },
    },
  },
  Text: {
    description: "A paragraph of plain text.",
    props: {
      text: { description: "The words, plain text without Markdown.", required: true, type: { kind: "string" } },
      tone: { description: "muted for secondary text such as a byline or a note.", type: { kind: "enum", values: ["default", "muted"], default: "default" } },
    },
  },
  Image: {
    description: "A picture with a description for people who can't see it.",
    props: {
      url: { description: "The image's https URL.", required: true, type: { kind: "string" } },
      description: { description: "What the picture shows, for a screen reader; never \"image of\".", required: true, type: { kind: "string" } },
      aspect: { description: "The frame's shape; the picture fills it.", type: { kind: "enum", values: ["landscape", "square", "portrait", "wide"], default: "landscape" } },
    },
  },
  Badge: {
    description: "A short label for a status or a category, such as \"Vegetarian\". neutral is a solid secondary badge: its fill and words use the theme's secondary and secondary-foreground unchanged in light and dark (badge.spec.json).",
    props: {
      text: { description: "One to three words.", required: true, type: { kind: "string" } },
      tone: { description: "neutral unless the label is a status.", type: { kind: "enum", values: TONES, default: "neutral" } },
    },
  },
  List: {
    description: "A list of short plain-text items, such as ingredients or steps.",
    props: {
      items: { description: "The items, in order.", required: true, type: { kind: "strings" } },
      ordered: { description: "true numbers the items, for steps that happen in order.", type: { kind: "boolean", default: false } },
    },
  },
  DescriptionList: {
    description: "Pairs of a term and its detail, such as \"Time\" and \"25 min\".",
    props: { items: { description: "The pairs, each { term, detail }.", required: true, type: { kind: "terms" } } },
  },
  Separator: {
    description: "A hairline between groups of content.",
    props: {},
  },
  Alert: {
    description: "A message the person should notice: a warning, an error, a success or information.",
    props: {
      title: { description: "One line saying what happened.", required: true, type: { kind: "string" } },
      text: { description: "What to do about it, if anything.", type: { kind: "string" } },
      tone: { description: "How serious it is.", type: { kind: "enum", values: ["info", "success", "warning", "danger"], default: "info" } },
    },
  },
  TextField: {
    description: "A field the person types an answer into. It starts with what the data model holds at value and writes their answer there; bind an ActionButton's input to the same path, and pressing it sends what they typed.",
    props: {
      label: { description: "What the field asks for, in a few words, such as \"Servings\".", required: true, type: { kind: "string" } },
      value: { description: "Where the answer goes, as a JSON pointer into the data model, such as /servings.", required: true, type: { kind: "path" } },
      hint: { description: "One line under the field saying what to enter, when the label isn't enough.", type: { kind: "string" } },
      type: { description: "text for words; number when the answer is a number, which the field writes as one.", type: { kind: "enum", values: ["text", "number"], default: "text" } },
      multiline: { description: "true for a longer answer over several lines, such as a note.", type: { kind: "boolean", default: false } },
    },
  },
  Checkbox: {
    description: "A yes-or-no choice the person ticks. It starts with what the data model holds at value and writes true or false there.",
    props: {
      label: { description: "The choice, said so that ticking it means yes, such as \"Make it vegetarian\".", required: true, type: { kind: "string" } },
      value: { description: "Where the answer goes, as a JSON pointer into the data model, such as /vegetarian.", required: true, type: { kind: "path" } },
      hint: { description: "One line under the choice, when the label isn't enough.", type: { kind: "string" } },
    },
  },
  Select: {
    description: "One choice from a short list. It starts with what the data model holds at value and writes the chosen option there, as text.",
    props: {
      label: { description: "What the person is choosing, in a few words, such as \"Oven\".", required: true, type: { kind: "string" } },
      value: { description: "Where the choice goes, as a JSON pointer into the data model, such as /oven.", required: true, type: { kind: "path" } },
      options: { description: "The choices, in order, as the person reads them.", required: true, type: { kind: "strings" } },
      hint: { description: "One line under the list, when the label isn't enough.", type: { kind: "string" } },
    },
  },
});

/** The components a person answers with: each writes to the data model at its `value`. */
export const INPUT_COMPONENTS: readonly string[] = Object.freeze(["TextField", "Checkbox", "Select"]);

export const ACTION_BUTTON: ComponentSpec = {
  description: "A button for one of the app's declared actions. Its label and what pressing it does come from the action, so you choose only the action, the input you prepared and its emphasis.",
  props: {
    action: { description: "The action's id.", required: true, type: { kind: "action" } },
    input: { description: "The input you prepared, by field name; a value may bind to the data model with {\"@path\"}, and one bound to a field the person fills in is read when they press. Never give input to a person-only action.", type: { kind: "input" } },
    emphasis: { description: "primary for the one main action on a surface; secondary for the rest.", type: { kind: "enum", values: ["primary", "secondary"], default: "secondary" } },
  },
};

/**
 * A button that changes what a surface shows, such as the next step or a look at the ingredients, and asks the app to
 * do nothing: pressing it sends one of the surface's own events to its Fluid program (src/fluid.mts), never an action,
 * so it needs no consent. It joins a catalog with a program (`fluidCatalog`), not HX's components, until Apple's tree
 * view draws it. Decision: docs/decisions/2026-12-14-ouro-fluid.md.
 */
export const VIEW_BUTTON: ComponentSpec = {
  description: "A button that changes what this surface shows, such as the next step or a look at the ingredients; it never asks the app to do anything.",
  props: {
    label: { description: "What pressing it shows, in a few words, such as \"Next step\".", required: true, type: { kind: "string" } },
    event: { description: "The surface's own event it sends, by name.", required: true, type: { kind: "string" } },
    value: { description: "What it sends with the event, such as the name of the item it picks.", type: { kind: "string" } },
    emphasis: { description: "primary for the one main control on a surface; secondary for the rest.", type: { kind: "enum", values: ["primary", "secondary"], default: "secondary" } },
    current: { description: "true when it stands for what the surface shows now, such as the item picked.", type: { kind: "boolean", default: false } },
  },
};

// ---------------------------------------------------------------------------------------------------------------
// The action and consent rules for a composed button
// ---------------------------------------------------------------------------------------------------------------

/** An action's consent class (src/actions.mts). */
export type Consent = "read" | "write" | "consequential" | "person-only";
/** What pressing an action's button does: run it, confirm then run it, or hand the person to the app's own screen. */
export type Press = "run" | "confirm" | "handoff";

export const pressOf = (consent: Consent): Press => (consent === "person-only" ? "handoff" : consent === "consequential" ? "confirm" : "run");

/** The typed refusal every agent door answers a person-only action with (src/actions.mts `refusal`), as JSON. */
export interface Refusal {
  ax: "outcome/1";
  action: string;
  state: "refused";
  summary: string;
  error: { code: "person-only"; exit: number; thing: string; problem: string; fix: null; message: string };
  [k: string]: unknown;
}

/** An action as the catalog carries it, for renderers that have only the catalog. */
export interface CatalogAction {
  consent: Consent;
  press: Press;
  label: string;
  description: string;
  /** For a consequential action: the question its confirm card asks, word for word (`actionText`); the description when absent. */
  confirm?: string;
  input: Record<string, { label: string; kind: "string" | "number" | "integer" | "boolean" | "enum"; optional: boolean; values?: string[]; shownAs?: string }>;
  /** For a person-only action: where the person does it, and the refusal every agent door answers. */
  personOnly?: { how: string; refusal: Refusal };
}

/** What a renderer needs from a catalog, in any format: its id, its components and what each action's button does. */
export interface Catalog {
  catalogId: string;
  components: Record<string, ComponentSpec>;
  actions: Record<string, CatalogAction>;
}

/**
 * The components an agent's catalog may never hold: a dot in a name means a part of an app's own screens
 * (src/screen.mts), which a card could use to pretend to be the app. Whatever takes an agent's catalog checks it.
 */
export function agentCatalogProblems(cat: Pick<Catalog, "components">): TreeProblem[] {
  return Object.keys(cat.components ?? {})
    .filter((name) => name.includes("."))
    .map((name) => ({ path: `/components/${name}`, message: `${name} is a screen part, not for an agent's catalog. Fix: remove it from the agent's catalog.` }));
}

/**
 * HX's components, plus ActionButton when the catalog has actions, plus the app's own `local` components. A catalog
 * can't widen or replace HX's specs: a local component has a name HX doesn't (`localComponentProblems`).
 */
export const componentsFor = (actions: Readonly<Record<string, CatalogAction>>, local: Readonly<Record<string, ComponentSpec>> = {}): Record<string, ComponentSpec> => ({
  ...COMPONENTS,
  ...(Object.keys(actions).length ? { ActionButton: ACTION_BUTTON } : {}),
  ...local,
});

const LOCAL_KINDS = ["string", "strings", "children", "enum", "boolean", "level", "terms"];

/**
 * Why an app's own components can't join its catalog, or an empty list when they can. A local component is data, a
 * name, a line for the agent and typed props; it draws with a renderer the app registers, so it can't hold an action,
 * an input or a data binding, which are what carry consent, and it can't take HX's name.
 */
export function localComponentProblems(local: unknown): string[] {
  if (!isObj(local)) return ["components is an object of { name: spec }."];
  const problems: string[] = [];
  for (const [name, spec] of Object.entries(local)) {
    const at = `component ${name}`;
    if (!/^[A-Z][A-Za-z0-9]*$/.test(name)) problems.push(`${at}: a name starts with a capital letter and holds letters and digits.`);
    if (Object.hasOwn(COMPONENTS, name) || name === "ActionButton" || name === "ViewButton") problems.push(`${at}: ${name} is Ouro HX's. Fix: give your own component another name, such as App${name}.`);
    if (!isObj(spec) || typeof spec.description !== "string" || !spec.description || !isObj(spec.props)) {
      problems.push(`${at}: is { description, props }.`);
      continue;
    }
    for (const [key, prop] of Object.entries(spec.props)) {
      if (!/^[a-z][A-Za-z0-9]*$/.test(key) || key in Object.prototype) {
        problems.push(`${at}: prop ${key} starts with a lower-case letter, holds letters and digits, and isn't a built-in such as constructor or toString.`);
        continue;
      }
      const t = isObj(prop) && isObj(prop.type) ? prop.type : undefined;
      if (!isObj(prop) || typeof prop.description !== "string" || !t || typeof t.kind !== "string") problems.push(`${at}: prop ${key} is { description, type: { kind } }.`);
      else if (!LOCAL_KINDS.includes(t.kind)) problems.push(`${at}: prop ${key} is ${t.kind}; a local component's props are ${LOCAL_KINDS.join(", ")}.`);
      else if (t.kind === "enum" && !(Array.isArray(t.values) && t.values.length > 0 && t.values.every((v) => typeof v === "string") && t.values.includes(t.default as string))) problems.push(`${at}: prop ${key} is an enum with values and a default among them.`);
      else if ((t.kind === "boolean" && typeof t.default !== "boolean") || (t.kind === "level" && ![1, 2, 3].includes(t.default as number))) problems.push(`${at}: prop ${key} needs its default.`);
    }
  }
  return problems;
}

/** Why an agent can't press a button through the screen, whatever the format asked: agents use their own doors. */
export function agentPressProblem(cat: Catalog, name: unknown): { message: string; refusal?: Refusal } {
  const a = typeof name === "string" ? own(cat.actions, name) : undefined;
  if (a?.personOnly) return { message: a.personOnly.refusal.summary, refusal: a.personOnly.refusal };
  if (a) return { message: `${name} is an action, and agents run actions through their own tool (MCP ${name}), not through the person's screen.` };
  return { message: `This catalog has no functions an agent may call${typeof name === "string" ? `, so ${name} is not one` : ""}.` };
}

// ---------------------------------------------------------------------------------------------------------------
// The names a screen reader speaks and voice control listens for
// ---------------------------------------------------------------------------------------------------------------

// ---- Ouro HX's accessible-name rule (standard/hx/accessible-names.md). src/accessible-name.mts is its source, and
// ---- pnpm hx:names copies it into src/actions.mts, src/composed.mts, src/chat-choice.mts and src/ideas.mts byte for byte. Begin.

/** What can be wrong with an accessible name, in the order the rule checks it. */
export type NameProblem = "empty" | "not-one-line" | "no-letter-or-number" | "machine-id" | "visible-words-missing";

/** A machine id found in text: its kind, as Ouro check's `machine-id` rule names it, and the id. */
export interface MachineId {
  kind: "a GUID" | "a hex id" | "a token";
  id: string;
}

// A line break, a tab or another control character: a name is read as one line.
const NAME_BREAK = /[\p{Cc}\p{Zl}\p{Zp}]/u;
// A letter or a number, in any script: something a screen reader reads as a word and a person can say.
const NAME_SAYABLE = /[\p{L}\p{N}]/u;
// Web's machine-id detectors (Ouro check's `machine-id` rule), with \w written out so every kit's regex engine reads them alike.
const NAME_GUID = /(?<![A-Za-z0-9_-])[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}(?![A-Za-z0-9_-])/i;
const NAME_HEX = /(?<![A-Za-z0-9_#])(?=[0-9a-f]*[0-9])(?=[0-9a-f]*[a-f])[0-9a-f]{7,}(?![A-Za-z0-9_])/i;
const NAME_TOKEN = /(?<![A-Za-z0-9_+/=-])[A-Za-z0-9+/_-]{20,}={0,2}(?![A-Za-z0-9_+/=-])/g;

/**
 * The first machine id in some text, or null (standard/hx/machine-ids.md): a GUID; a hex run of 7 or more characters
 * with a letter and a digit, such as a commit hash; or a token of 20 or more letters and digits that switches between
 * lowercase, uppercase and digits as a random string does. A colour (`#3b82f6`), a version, a path and a slug with a
 * word in it pass.
 */
export function machineIdIn(text: string): MachineId | null {
  const guid = NAME_GUID.exec(text);
  if (guid) return { kind: "a GUID", id: guid[0] };
  const hex = NAME_HEX.exec(text);
  if (hex) return { kind: "a hex id", id: hex[0] };
  for (const [t] of text.matchAll(NAME_TOKEN)) {
    if (!/[0-9]/.test(t) || !/[a-z]/.test(t) || !/[A-Z]/.test(t)) continue;
    if (t.includes("/") && !/[+=]/.test(t)) continue;
    if (/[-_]/.test(t) && t.split(/[-_]/).some((part) => /^[A-Za-z]{4,}$/.test(part))) continue;
    const kind = (c: string) => (/[0-9]/.test(c) ? 0 : /[a-z]/.test(c) ? 1 : /[A-Z]/.test(c) ? 2 : 3);
    let switches = 0;
    for (let i = 1; i < t.length; i++) if (kind(t.charAt(i)) !== kind(t.charAt(i - 1))) switches++;
    if (switches >= 6 && switches / t.length >= 0.3) return { kind: "a token", id: t };
  }
  return null;
}

/**
 * The words voice control listens for in some text, in order: W3C's label-in-name algorithm (ACT rule 2ee8b8), in the
 * order axe-core runs it, made to give the same words on every kit. A symbol (™, ©, an emoji) becomes a space first, so
 * it never turns into letters. Then the text is put in Unicode's NFKD form and lowercased, with ß read as ss, final ς
 * as σ and dotless ı as i, as axe-core's case folding reads them; words in round brackets are left out, as people don't
 * usually say them; and combining marks are dropped, so an accent, a point or a vowel sign doesn't change a word. A run
 * of letters that have case, and digits, is a word. A letter of a script without case (Chinese, Japanese, Thai, Hebrew,
 * Arabic) is a word by itself, since such a script may not put spaces between words, and anything else (a space, a
 * hyphen, an apostrophe) ends a word.
 */
export function nameWords(text: string): string[] {
  let folded = text.replace(/\p{S}/gu, " ").normalize("NFKD").toLowerCase();
  folded = folded.replace(/\u00df/g, "ss").replace(/\u03c2/g, "\u03c3").replace(/\u0131/g, "i");
  for (let before = ""; before !== folded; ) [before, folded] = [folded, folded.replace(/\([^()]*\)/g, " ")];
  const words: string[] = [];
  let word = "";
  for (const c of folded.replace(/\p{M}/gu, "")) {
    if (/[\p{Lu}\p{Ll}\p{Lt}\p{N}]/u.test(c)) word += c;
    else {
      if (word) words.push(word);
      word = "";
      if (/[\p{Lm}\p{Lo}]/u.test(c)) words.push(c);
    }
  }
  if (word) words.push(word);
  return words;
}

/** Whether `want` appears in `have` as a run of whole words, in its order; nothing to want is always there. */
function nameIncludes(have: readonly string[], want: readonly string[]): boolean {
  for (let i = 0; i + want.length <= have.length; i++) if (want.every((w, j) => have[i + j] === w)) return true;
  return false;
}

/**
 * Every way a name breaks the rule, in order; empty when it is well formed. `visible` is the words the control shows,
 * when it shows any: the name includes them, in their order, so a person using voice control can say what they see.
 * An empty name has only that problem.
 */
export function nameProblems(name: unknown, visible?: string): NameProblem[] {
  if (typeof name !== "string" || name.trim() === "") return ["empty"];
  const problems: NameProblem[] = [];
  if (NAME_BREAK.test(name)) problems.push("not-one-line");
  if (!NAME_SAYABLE.test(name)) problems.push("no-letter-or-number");
  if (machineIdIn(name)) problems.push("machine-id");
  if (visible !== undefined && !nameIncludes(nameWords(name), nameWords(visible))) problems.push("visible-words-missing");
  return problems;
}

/**
 * What is wrong with a name, as sentences a developer reads, each with its fix; undefined when it is well formed. It
 * reads after the name's own field: `label is empty, so a screen reader says only what kind of thing it is. Fix: …`.
 */
export function nameFault(name: unknown, visible?: string): string | undefined {
  const said = nameProblems(name, visible).map((p) => {
    if (p === "empty") return "is empty, so a screen reader says only what kind of thing it is. Fix: the words a person sees on it, or a few words saying what it does.";
    if (p === "not-one-line") return "breaks the line or holds a tab or another control character. Fix: one line of plain words.";
    if (p === "no-letter-or-number") return "holds no letter or number, so a screen reader reads out symbols and a person using voice control has nothing to say. Fix: words, such as \"Close\" for ×.";
    if (p === "machine-id") {
      const found = machineIdIn(String(name));
      return `holds ${found?.kind ?? "a machine id"}, ${JSON.stringify(found?.id ?? "")}, which no person can read or say (standard/hx/machine-ids.md). Fix: the thing's name, a title or plain words; keep the id in code.`;
    }
    return `leaves out ${JSON.stringify(visible)}, the words it shows, so voice control can't find it by what a person sees. Fix: include those words in their order, best at the start.`;
  });
  return said.length ? said.map((s, i) => (i ? `It also ${s}` : s)).join(" ") : undefined;
}

// ---- End of Ouro HX's accessible-name rule.

// ---------------------------------------------------------------------------------------------------------------
// The tree every renderer draws
// ---------------------------------------------------------------------------------------------------------------

/** A value bound to the data model: `{ "@path": "/servings" }`. In a tree, the path is absolute. */
export const isBinding = (v: unknown): v is { "@path": string } => isObj(v) && typeof v["@path"] === "string" && Object.keys(v).length === 1;

/** A pointer segment that would reach an object's prototype instead of the data: never followed or written. */
const UNSAFE_KEYS = new Set(["__proto__", "constructor", "prototype"]);
const segments = (pointer: string) => pointer.replace(/^\//, "").split("/").map((k) => k.replace(/~1/g, "/").replace(/~0/g, "~"));

/** Whether no segment of a pointer, absolute or relative, names an object's prototype (ouro-ui-core#91). */
export const isSafePointer = (pointer: string): boolean => !segments(pointer).some((k) => UNSAFE_KEYS.has(k));

/** Whether a pointer stays in the data: absolute, and safe. */
export const isDataPointer = (pointer: string): boolean => pointer.startsWith("/") && isSafePointer(pointer);

/** Reads a JSON pointer (RFC 6901). A missing value is undefined, and so is anything the data doesn't itself hold. */
export function getPointer(data: Json, pointer: string): Json | undefined {
  if (pointer === "" || pointer === "/") return data;
  let cur: Json | undefined = data;
  for (const raw of pointer.replace(/^\//, "").split("/")) {
    const key = raw.replace(/~1/g, "/").replace(/~0/g, "~");
    if (Array.isArray(cur)) cur = /^\d+$/.test(key) ? cur[Number(key)] : undefined;
    else if (cur && typeof cur === "object") cur = Object.hasOwn(cur, key) ? (cur as Obj)[key] : undefined;
    else return undefined;
    if (cur === undefined) return undefined;
  }
  return cur;
}

/**
 * Writes a JSON pointer, creating objects on the way; null deletes. It returns a copy and leaves `data` as it was. A
 * pointer with a segment that names an object's prototype writes nothing.
 */
export function setPointer(data: Json, pointer: string, value: Json): Json {
  if (pointer === "" || pointer === "/") return value === null ? {} : value;
  const keys = segments(pointer);
  if (keys.some((k) => UNSAFE_KEYS.has(k))) return data;
  const root: Json = data && typeof data === "object" ? structuredClone(data) : {};
  let cur = root as Obj | Json[];
  keys.forEach((k, i) => {
    const last = i === keys.length - 1;
    const container = cur as Obj & Json[];
    const index = Array.isArray(cur) && /^\d+$/.test(k) ? Number(k) : k;
    if (last) {
      if (value === null) {
        if (Array.isArray(cur) && typeof index === "number") cur.splice(index, 1);
        else delete (cur as Obj)[k];
      } else (container as unknown as Record<string | number, Json>)[index] = value;
      return;
    }
    const next = Object.hasOwn(container, index) ? (container as unknown as Record<string | number, Json>)[index] : undefined;
    if (!next || typeof next !== "object") (container as unknown as Record<string | number, Json>)[index] = {};
    cur = (container as unknown as Record<string | number, Json>)[index] as Obj;
  });
  return root;
}

/** A value as text: numbers and booleans as written, null and missing as "", others as JSON (A2UI's conversion too). */
export function asText(v: Json | undefined): string {
  if (v === undefined || v === null) return "";
  if (typeof v === "string") return v;
  if (typeof v === "number" || typeof v === "boolean") return String(v);
  return JSON.stringify(v);
}

/** The input fields a confirm sheet has a row for, in order: each prepared one, less a name that stands in for an id. */
function confirmKeys(a: CatalogAction, input: Obj): string[] {
  const names = new Set(Object.entries(a.input).filter(([k, f]) => Object.hasOwn(input, k) && f.shownAs !== undefined && Object.hasOwn(a.input, f.shownAs)).map(([, f]) => f.shownAs!));
  return Object.keys(a.input).filter((k) => Object.hasOwn(input, k) && !names.has(k));
}

/**
 * The rows of a confirm sheet: each prepared input with the person's label. An id shows its name (the app's resolver,
 * else the sibling `shownAs` names, else the value itself), with the id as `raw` when the name replaced it; a name
 * field that stands in for an id has no row of its own. Only an id field (one with `shownAs`) shows a name; every
 * other row shows exactly what will be sent.
 */
function confirmFields(action: string, a: CatalogAction, input: Obj, options: ResolveOptions): { label: string; value: string; raw?: string; bind?: string }[] {
  return confirmKeys(a, input)
    .map((k) => [k, a.input[k]!] as const)
    .map(([k, f]) => {
      // The person's own answer, read when they press (resolveButton): it shows as they wrote it.
      const bound = input[k];
      if (isBinding(bound)) return { label: f.label, value: "", bind: bound["@path"] };
      const raw = asText(input[k]);
      const sibling = f.shownAs !== undefined ? own(input, f.shownAs) : undefined;
      const prepared = typeof sibling === "string" && sibling.trim() !== "" ? sibling.trim() : undefined;
      // Only an id field (one with shownAs) shows a name; every other row shows exactly what will be sent.
      const value = (f.shownAs !== undefined ? (options.label?.({ action, field: k, value: raw, input }) ?? prepared) : undefined) ?? raw;
      return value === raw ? { label: f.label, value } : { label: f.label, value, raw };
    });
}

/** What a resolver is asked to name: one prepared input of a button that confirms. */
export interface LabelContext {
  action: string;
  field: string;
  /** The prepared value, as text: the id. */
  value: string;
  /** Every prepared input of the button. */
  input: Obj;
}

export interface ResolveOptions {
  /**
   * The app's own word for an id, from its own data, such as a recipe's title for `rcp_lemon_orzo`; undefined to leave it
   * to the field's `shownAs`, then to the value itself. It is asked for each id field a confirm sheet shows (one whose
   * catalog input has `shownAs`), and wins over what the agent prepared, since the agent's text is the one thing the
   * person can't check. Every other row shows exactly what will be sent.
   */
  label?: (context: LabelContext) => string | undefined;
}

/**
 * A node of the composed tree: the component, its props with every value resolved and every default filled, and its
 * children. An adapter produces it; every renderer draws exactly it. An ActionButton's label, consent, press, confirm
 * sheet and handoff come from the catalog (`actionButtonProps`), never from the format.
 */
export interface ComposedNode {
  /** The component's id, which a press names as its source. A template's instances share it. */
  id: string;
  component: string;
  props: Obj;
  children: ComposedNode[];
}

/** The props of an ActionButton for an action and the input an agent prepared: everything else comes from the catalog. */
export function actionButtonProps(cat: Catalog, action: string, prepared: Obj, options: ResolveOptions = {}): Obj {
  const a = cat.actions[action]!;
  const input: Obj = a.personOnly ? {} : prepared;
  const props: Obj = { action, label: a.label, consent: a.consent, press: a.press, input };
  if (a.press === "confirm") props.confirm = { title: a.label, description: a.confirm ?? a.description, fields: confirmFields(action, a, input, options) };
  if (a.personOnly) props.handoff = a.personOnly.how;
  return props;
}

/** A problem in a composed tree: a JSON pointer into it, and one sentence; the typed refusal when one applies. */
export interface TreeProblem {
  path: string;
  message: string;
  refusal?: Refusal;
}

/** A JSON object (not null, not an array). The A2UI adapter uses it too, so the modules declare no name twice. */
export const isObj = (v: unknown): v is Record<string, unknown> => typeof v === "object" && v !== null && !Array.isArray(v);

/**
 * A catalog entry by a name a sender chose, only when the catalog itself has it: `constructor` or `toString` is never a
 * component, an action or an input field (ouro-ui-core#91).
 */
export const own = <T,>(record: Readonly<Record<string, T>>, key: string): T | undefined => (Object.hasOwn(record, key) ? record[key] : undefined);
const BUTTON_PROPS = ["action", "label", "consent", "press", "input", "confirm", "handoff", "emphasis", "@label"];
/** The prop holding the words each component shows as its own, which an `@label` naming it must include (WCAG 2.5.3). */
const SHOWN_WORDS: Readonly<Record<string, string>> = Object.freeze({ ActionButton: "label", ViewButton: "label", TextField: "label", Checkbox: "label", Select: "label", Heading: "text", Text: "text", Badge: "text", Alert: "title" });
/** The prop that names each control and picture when no `@label` does: what a screen reader speaks for it. */
const NAMED_BY: Readonly<Record<string, string>> = Object.freeze({ ActionButton: "label", ViewButton: "label", TextField: "label", Checkbox: "label", Select: "label", Image: "description" });

/**
 * A node's names against Ouro HX's accessible-name rule (`name.well-formed`): its `@label`, which includes the words the
 * node shows, so a person using voice control can say what they see; else the prop that names a control or a picture;
 * and each of a Select's options, which a person picks by its name.
 */
function nodeNameProblems(problems: TreeProblem[], component: string, props: Record<string, unknown>, at: string): void {
  const check = (key: string, what: string, value: unknown, visible?: string) => {
    const fault = nameFault(value, visible);
    if (fault) problems.push({ path: `${at}/props/${key}`, message: `${what} ${fault}` });
  };
  const shown = own(SHOWN_WORDS, component);
  const visible = shown === undefined ? undefined : props[shown];
  if (typeof props["@label"] === "string") check("@label", "@label", props["@label"], typeof visible === "string" ? visible : undefined);
  else {
    const key = own(NAMED_BY, component);
    if (key !== undefined && typeof props[key] === "string") check(key, key, props[key]);
  }
  if (component === "Select" && Array.isArray(props.options)) props.options.forEach((o, i) => typeof o === "string" && check(`options/${i}`, `option ${i + 1}`, o));
}

function checkProp(problems: TreeProblem[], key: string, p: Prop, v: unknown, at: string): void {
  const t = p.type;
  const bad = (expected: string) => problems.push({ path: at, message: `${key} is ${expected}, got ${JSON.stringify(v)}.` });
  switch (t.kind) {
    case "string":
      if (typeof v !== "string") bad("text");
      break;
    case "strings":
      if (!Array.isArray(v) || !v.every((s) => typeof s === "string")) bad("a list of text");
      break;
    case "boolean":
      if (typeof v !== "boolean") bad("true or false");
      break;
    case "enum":
      if (typeof v !== "string" || !t.values.includes(v)) bad(`one of ${t.values.join(", ")}`);
      break;
    case "level":
      if (v !== 1 && v !== 2 && v !== 3) bad("1, 2 or 3");
      break;
    case "path":
      if (typeof v !== "string" || !isDataPointer(v)) bad("a JSON pointer into the data model, such as /servings");
      else {
        // The renderer writes the person's answer there (text, a number, true or false), so it is held to the same depth.
        const deep = writeTooNested(v, null, at, at);
        if (deep) problems.push(deep);
      }
      break;
    case "terms":
      if (!Array.isArray(v) || !v.every((it) => isObj(it) && typeof it.term === "string" && typeof it.detail === "string" && Object.keys(it).length === 2)) bad("a list of { term, detail } text");
      break;
    case "children":
    case "action":
    case "input":
      break;
  }
}

/**
 * A confirm sheet's rows against the rows the catalog gives for the prepared input: the same fields, in order, with the
 * catalog's labels, and each row showing what will be sent (its `raw`, or its `value` when it has none) or, for a bound
 * input, the same binding. Only the words shown for an id may differ, since the app's own resolver names it.
 */
function confirmRowProblems(problems: TreeProblem[], id: string, a: CatalogAction, input: Obj, rows: unknown[], at: string): void {
  const expected = confirmFields(id, a, input, {});
  const keys = confirmKeys(a, input);
  const bad = () => problems.push({ path: at, message: `${id}'s confirm sheet shows a row for each prepared input, with its label and the value that will be sent; the catalog's rows are ${JSON.stringify(expected)}.` });
  if (rows.length !== expected.length) return void bad();
  rows.forEach((row, i) => {
    const want = expected[i]!;
    if (!isObj(row) || row.label !== want.label) return void bad();
    if (want.bind !== undefined) {
      if (row.bind !== want.bind || row.raw !== undefined) bad();
    } else if (row.bind !== undefined || typeof row.value !== "string") bad();
    // An id field may show a name, with the id beside it; any other row shows exactly what will be sent.
    else if (a.input[keys[i]!]!.shownAs !== undefined ? (row.raw ?? row.value) !== (want.raw ?? want.value) : row.value !== want.value || row.raw !== undefined) bad();
  });
}

/**
 * How many lists and objects deep a value core's validators read may nest (ouro-ui-core#205). It is counted from the
 * value a validator is given (a stream, a tree or an update), which is one deep when it is a list or an object, and a
 * value that holds itself nests without end. Each validator checks it first, without recursion, so none of its walks
 * that recurse can exhaust the stack. A value written into the data model counts one level more for each segment of
 * its pointer, so nothing a validator accepts leaves the data model deeper either. Every kit refuses past it with the
 * same words once it adopts it (ourostack/ouro-ui-windows#102, ourostack/ouro-ui-android#109,
 * ourostack/ouro-ui-apple#316); its JSON reader must read deeper than this, so that its validator does the refusing.
 */
export const MAX_NESTING = 256;

/**
 * Where a value first nests more than MAX_NESTING lists and objects deep, in the order JSON.stringify writes it, or
 * undefined. `above` is how many lists and objects the value sits inside. The walk keeps its own stack, so a value of
 * any depth gets an answer, and a list or object inside itself is too deep where it first holds itself.
 */
export function tooNestedAt(value: unknown, at = "", above = 0): string | undefined {
  const open = new Set<object>();
  const stack: { node: Record<string, unknown>; keys: string[]; next: number; at: string }[] = [];
  const enter = (v: unknown, p: string): string | undefined => {
    if (typeof v !== "object" || v === null) return undefined;
    if (above + stack.length >= MAX_NESTING || open.has(v)) return p;
    open.add(v);
    stack.push({ node: v as Record<string, unknown>, keys: Object.keys(v), next: 0, at: p });
    return undefined;
  };
  let found = enter(value, at);
  while (found === undefined && stack.length) {
    const top = stack[stack.length - 1]!;
    const key = top.keys[top.next++];
    if (key === undefined) {
      open.delete(top.node);
      stack.pop();
    } else found = enter(top.node[key], `${top.at}/${key.replace(/~/g, "~0").replace(/\//g, "~1")}`);
  }
  return found;
}

/** The problem every validator gives where a value nests past MAX_NESTING, in the words every kit shares. */
export const tooNested = (path: string): TreeProblem => ({ path, message: `This value is more than ${MAX_NESTING} lists and objects deep; nest less.` });

/**
 * The problem with writing `value` at `pointer` when it would leave the data model nested past MAX_NESTING, or undefined.
 * setPointer puts the value inside one list or object per segment, making each the data lacks, even to delete. A
 * pointer that alone goes past the limit is refused at `pointerAt`; otherwise the value is, where it first goes past.
 */
export function writeTooNested(pointer: string, value: unknown, pointerAt: string, valueAt: string): TreeProblem | undefined {
  const depth = pointer === "" || pointer === "/" ? 0 : segments(pointer).length;
  if (depth > MAX_NESTING) return { path: pointerAt, message: `This pointer goes more than ${MAX_NESTING} lists and objects deep; nest less.` };
  const at = tooNestedAt(value, valueAt, depth);
  return at === undefined ? undefined : tooNested(at);
}

/**
 * Every problem in a composed tree against a catalog: each component is the catalog's, each prop is resolved and of its
 * kind, each name is well formed (Ouro HX's accessible-name rule), and each ActionButton is exactly what the catalog
 * says its action's button is, so no adapter and no sender can relabel a button or loosen its consent. A tree nested
 * past MAX_NESTING has that one problem. An empty list means it renders.
 */
export function validateTree(cat: Catalog, node: unknown, path = ""): TreeProblem[] {
  // Checked first, without recursion, so the walk below can't exhaust the stack.
  const nested = tooNestedAt(node, path);
  if (nested !== undefined) return [tooNested(nested)];
  const problems: TreeProblem[] = [];
  const visit = (n: unknown, at: string): void => {
    if (!isObj(n) || typeof n.id !== "string" || typeof n.component !== "string" || !isObj(n.props) || !Array.isArray(n.children)) {
      problems.push({ path: at, message: "A node is { id, component, props, children }." });
      return;
    }
    const spec = own(cat.components, n.component);
    if (!spec) {
      problems.push({ path: `${at}/component`, message: `${JSON.stringify(n.component)} is not in this catalog; use one of ${Object.keys(cat.components).join(", ")}.` });
      return;
    }
    const props = n.props;
    const allowed = n.component === "ActionButton" ? BUTTON_PROPS : [...Object.keys(spec.props).filter((k) => spec.props[k]!.type.kind !== "children"), "@label"];
    for (const key of Object.keys(props)) if (!allowed.includes(key)) problems.push({ path: `${at}/props/${key}`, message: `${n.component} has no ${key}.` });
    if (props["@label"] !== undefined && typeof props["@label"] !== "string") problems.push({ path: `${at}/props/@label`, message: "@label is text." });
    for (const [key, p] of Object.entries(spec.props)) {
      if (p.type.kind === "children" || p.type.kind === "action" || p.type.kind === "input") continue;
      const v = props[key];
      if (v === undefined) {
        if (p.required) problems.push({ path: `${at}/props/${key}`, message: `${n.component} needs ${key}: ${p.description}` });
        continue;
      }
      checkProp(problems, key, p, v, `${at}/props/${key}`);
    }
    nodeNameProblems(problems, n.component, props, at);
    if (n.component === "ActionButton") {
      const id = props.action;
      const a = typeof id === "string" ? own(cat.actions, id) : undefined;
      if (!a || typeof id !== "string") problems.push({ path: `${at}/props/action`, message: `${JSON.stringify(id)} is not one of the app's actions: ${Object.keys(cat.actions).join(", ")}.` });
      else {
        const input = props.input;
        // A field the input only inherits is in no row and passes no check here, yet the app's handler reads it like
        // its own (ouro-ui-core#90); a value JSON drops or changes reaches the app as something else.
        const notJson = isObj(input) ? nonJsonAt(input, `${at}/props/input`, new Set()) : undefined;
        if (!isObj(input)) problems.push({ path: `${at}/props/input`, message: "input is an object of field values." });
        else if (a.personOnly && Object.keys(input).length) problems.push({ path: `${at}/props/input`, message: a.personOnly.refusal.summary, refusal: a.personOnly.refusal });
        else if (notJson !== undefined) problems.push({ path: notJson, message: "input is JSON: text, finite numbers, true, false, null, lists and plain objects, so no field reaches the app unchecked." });
        else {
          for (const [k, v] of Object.entries(input)) {
            // A field the catalog doesn't carry would be sent without a row on the confirm sheet.
            if (own(a.input, k) === undefined) problems.push({ path: `${at}/props/input/${k}`, message: `${id} has no input ${k}; its fields are ${Object.keys(a.input).join(", ") || "none"}.` });
            if (isObj(v) && "@path" in v && !(isBinding(v) && isDataPointer(v["@path"]))) problems.push({ path: `${at}/props/input/${k}`, message: `${k} is a value, or {"@path": "/..."} bound to the data model.` });
          }
          const expected = actionButtonProps(cat, id, input as Obj);
          for (const key of ["label", "consent", "press", "handoff"]) {
            if (JSON.stringify(props[key]) !== JSON.stringify(expected[key])) problems.push({ path: `${at}/props/${key}`, message: `${id}'s ${key} is the catalog's ${JSON.stringify(expected[key] ?? null)}, never the sender's.` });
          }
          if (a.press === "confirm") {
            const c = props.confirm;
            if (!isObj(c) || c.title !== a.label || c.description !== (a.confirm ?? a.description) || !Array.isArray(c.fields)) problems.push({ path: `${at}/props/confirm`, message: `${id} confirms, with the catalog's title and description and a row per prepared input.` });
            else confirmRowProblems(problems, id, a, input as Obj, c.fields, `${at}/props/confirm/fields`);
          } else if (props.confirm !== undefined) problems.push({ path: `${at}/props/confirm`, message: `${id} doesn't confirm; only a consequential action does.` });
        }
      }
    }
    if (spec.props.children === undefined && n.children.length) problems.push({ path: `${at}/children`, message: `${n.component} has no children.` });
    n.children.forEach((c, i) => visit(c, `${at}/children/${i}`));
  };
  visit(node, path);
  return problems;
}

/**
 * How a person's press reached a button: a pointer, the keyboard or assistive technology. The action model's
 * PRESS_ORIGINS (src/actions.mts), copied, since this file imports nothing. It is for the press's record, never for
 * what runs, and it is a hint, not proof that a person pressed: a program can send any of them.
 */
export const PRESS_ORIGINS = Object.freeze(["pointer", "keyboard", "assistive-technology"] as const);
export type PressOrigin = (typeof PRESS_ORIGINS)[number];

/** What a press asks the app to do, in any format: the action, the prepared input, and that the person pressed it. */
export interface PersonPress {
  action: string;
  input: Obj;
  consent: Consent;
  /** The button's label, as the person read it. */
  label: string;
  by: "person";
  confirmed?: true;
  /** How the press that sends it arrived, when the renderer knows: for the app's record of the call. For a consequential action that is the press that confirmed it, not the one that opened its confirm sheet. */
  origin?: PressOrigin;
}

/**
 * A button as it stands when the person presses it: each input bound to the data model (`{"@path"}`) replaced by what
 * `data` holds there now (null when nothing), and each bound row of its confirm sheet showing that value. A renderer
 * calls it with its current data before it shows the confirm sheet or presses.
 */
export function resolveButton(button: ComposedNode, data: Json): ComposedNode {
  const p = button.props;
  if (!isObj(p.input) || !Object.values(p.input).some(isBinding)) return button;
  const input: Obj = Object.fromEntries(Object.entries(p.input).map(([k, v]) => [k, isBinding(v) ? (getPointer(data, v["@path"]) ?? null) : v]));
  const props: Obj = { ...p, input };
  if (isObj(p.confirm) && Array.isArray(p.confirm.fields)) {
    const fields = p.confirm.fields.map((row) => (isObj(row) && typeof row.bind === "string" ? { label: row.label as Json, value: asText(getPointer(data, row.bind)) } : row));
    props.confirm = { ...p.confirm, fields };
  }
  return { ...button, props };
}

/**
 * What pressing a composed button asks the app to do (after confirming, for a consequential one). A person-only button
 * never asks: it hands the person to the app's own screen. An adapter wraps it in its format's message. With `data`,
 * an input bound to a field the person filled in is read from it (resolveButton). With `origin`, the press says how it
 * arrived; every origin sends the same action and input. A confirmed press passes the origin of the press on the confirm
 * sheet's button.
 */
export function personPress(button: ComposedNode, confirmed?: boolean, data?: Json, origin?: PressOrigin): PersonPress {
  const p = (data === undefined ? button : resolveButton(button, data)).props;
  if (p.press === "handoff") throw new Error(`${String(p.action)} is person-only; its button hands the person to the app, so it sends no action.`);
  if (p.press === "confirm" && confirmed !== true) throw new Error(`${String(p.action)} is consequential; send its action only after the person confirms.`);
  if (origin !== undefined && !(PRESS_ORIGINS as readonly unknown[]).includes(origin)) throw new Error(`${String(p.action)}: origin ${JSON.stringify(origin)} is not how a press arrives. Fix: one of ${PRESS_ORIGINS.join(", ")}, or leave it out.`);
  return { action: p.action as string, input: p.input as Obj, consent: p.consent as Consent, label: p.label as string, by: "person", ...(p.press === "confirm" ? { confirmed: true as const } : {}), ...(origin === undefined ? {} : { origin }) };
}

// ---------------------------------------------------------------------------------------------------------------
// Updating a tree a renderer already draws
// ---------------------------------------------------------------------------------------------------------------

/**
 * A change to a tree a renderer already draws, so an agent sends what changed instead of the whole tree (A2UI's
 * `updateComponents` and `updateDataModel`). Each of `nodes` replaces the tree's one node with its id, children and all.
 * Each of `data` sets the value at its JSON pointer in the data model, and null deletes it (`setPointer`); `/` is the
 * whole data model. Nodes apply in order, each to the tree the ones before it left, then data, in order.
 */
export interface TreeUpdate {
  nodes?: ComposedNode[];
  data?: { path: string; value: Json }[];
}

/**
 * Every problem in an update that needs no tree: its shape, each node against the catalog (`validateTree`, at
 * `/nodes/<i>`) and each data path, which is absolute and never names an object's prototype (`isDataPointer`). An update
 * nested past MAX_NESTING has that one problem, and so does a write that would leave the data model nested past it. A
 * sender checks this; `applyTreeUpdate` checks it too, then the ids and the tree it gives.
 */
export function treeUpdateProblems(cat: Catalog, update: unknown): TreeProblem[] {
  const catalogProblems = agentCatalogProblems(cat);
  if (catalogProblems.length) return catalogProblems;
  const shape = "An update is { nodes?, data? }: nodes replace the tree's nodes by id, and data sets values by JSON pointer.";
  if (!isObj(update)) return [{ path: "", message: shape }];
  // Checked first, without recursion, so the walks below can't exhaust the stack.
  const nested = tooNestedAt(update);
  if (nested !== undefined) return [tooNested(nested)];
  const notJson = nonJsonAt(update, "", new Set());
  if (notJson !== undefined) return [{ path: notJson, message: "An update is JSON: text, finite numbers, true, false, null, lists and objects." }];
  const problems: TreeProblem[] = [];
  for (const key of Object.keys(update)) if (key !== "nodes" && key !== "data") problems.push({ path: `/${key}`, message: `An update has no ${key}. ${shape}` });
  const { nodes, data } = update;
  if (nodes !== undefined) {
    if (!Array.isArray(nodes)) problems.push({ path: "/nodes", message: "nodes is a list of nodes, each replacing the tree's node with its id." });
    else nodes.forEach((n, i) => problems.push(...validateTree(cat, n, `/nodes/${i}`)));
  }
  if (data !== undefined) {
    if (!Array.isArray(data)) problems.push({ path: "/data", message: "data is a list of { path, value }, each setting the data model at a JSON pointer." });
    else
      data.forEach((d, i) => {
        if (!isObj(d) || !("value" in d) || d.value === undefined || Object.keys(d).some((k) => k !== "path" && k !== "value")) problems.push({ path: `/data/${i}`, message: "A data entry is { path, value }: value is JSON, and null deletes." });
        else if (typeof d.path !== "string" || !isDataPointer(d.path)) problems.push({ path: `/data/${i}/path`, message: "path is a JSON pointer into the data model, such as /servings, and never names __proto__, constructor or prototype." });
        else {
          const deep = writeTooNested(d.path, d.value, `/data/${i}/path`, `/data/${i}/value`);
          if (deep) problems.push(deep);
        }
      });
  }
  return problems;
}

/** Where a value first stops being JSON (as JSON.stringify would lose or change it), or undefined when it is JSON. */
function nonJsonAt(v: unknown, at: string, seen: Set<object>): string | undefined {
  if (v === null || typeof v === "string" || typeof v === "boolean") return undefined;
  if (typeof v === "number") return Number.isFinite(v) ? undefined : at;
  if (typeof v !== "object" || seen.has(v) || (!Array.isArray(v) && Object.getPrototypeOf(v) !== Object.prototype && Object.getPrototypeOf(v) !== null)) return at;
  seen.add(v);
  const entries: [string, unknown][] = Array.isArray(v) ? Array.from(v, (x, i) => [String(i), x]) : Object.entries(v);
  for (const [k, x] of entries) {
    const found = nonJsonAt(x, `${at}/${k.replace(/~/g, "~0").replace(/\//g, "~1")}`, seen);
    if (found !== undefined) return found;
  }
  seen.delete(v);
  return undefined;
}

/** Why setting `pointer` in `data` would not give JSON: a list is written only at an index from 0 to its length. */
function listIndexProblem(data: Json, pointer: string): string | undefined {
  let cur: Json | undefined = data;
  for (const k of segments(pointer)) {
    if (Array.isArray(cur)) {
      if (!/^\d+$/.test(k) || Number(k) > cur.length) return `${pointer} names ${JSON.stringify(k)} in a list of ${cur.length}; in a list, a segment is an index from 0 to ${cur.length}.`;
      cur = cur[Number(k)];
    } else if (isObj(cur)) cur = Object.hasOwn(cur, k) ? cur[k] : undefined;
    else return undefined;
  }
  return undefined;
}

const countId = (n: ComposedNode, id: string): number => (n.id === id ? 1 : 0) + n.children.reduce((sum, c) => sum + countId(c, id), 0);
const replaceNode = (n: ComposedNode, by: ComposedNode): ComposedNode => (n.id === by.id ? by : { ...n, children: n.children.map((c) => replaceNode(c, by)) });

/**
 * A tree and its data model after an update (`TreeUpdate`), or every problem and no change: never a tree partly
 * updated. A node's id must name exactly one node of the tree: an id the tree lacks is a problem, never ignored, and so
 * is one a template's instances share (replace the node that holds them). The result passes `validateTree`, so an
 * update can't relabel a button or loosen its consent any more than a whole tree can. Problem paths point into the
 * update, or into the tree when the tree given is itself invalid. It changes neither input, and the result shares no
 * object with them.
 */
export function applyTreeUpdate(cat: Catalog, tree: ComposedNode, data: Json | undefined, update: unknown): { tree: ComposedNode; data: Json | undefined } | { problems: TreeProblem[] } {
  const shape = treeUpdateProblems(cat, update);
  if (shape.length) return { problems: shape };
  const given = validateTree(cat, tree);
  if (given.length) return { problems: given };
  const u = update as TreeUpdate;
  const problems: TreeProblem[] = [];
  let next = structuredClone(tree);
  (u.nodes ?? []).forEach((n, i) => {
    const found = countId(next, n.id);
    if (found === 0) problems.push({ path: `/nodes/${i}/id`, message: `${JSON.stringify(n.id)} is not in the tree; replace a node it has, or the node that should hold this one.` });
    else if (found > 1) problems.push({ path: `/nodes/${i}/id`, message: `${JSON.stringify(n.id)} names ${found} nodes, a template's instances; replace the node that holds them, by its own id.` });
    else next = replaceNode(next, structuredClone(n));
  });
  let model: Json | undefined = data === undefined ? undefined : structuredClone(data);
  (u.data ?? []).forEach((d, i) => {
    const base: Json = model ?? {};
    const index = listIndexProblem(base, d.path);
    if (index) return void problems.push({ path: `/data/${i}/path`, message: index });
    const written = setPointer(base, d.path, structuredClone(d.value));
    if (!isObj(written)) return void problems.push({ path: `/data/${i}/value`, message: "The data model is an object; set / only to an object." });
    model = written;
  });
  if (problems.length) return { problems };
  const invalid = validateTree(cat, next);
  return invalid.length ? { problems: invalid } : { tree: next, data: model };
}
