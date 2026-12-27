export const A2UI_VERSION = "1.0";

// A2UI_VERSION above is A2UI's protocol version these catalogs target. (No comment goes before the first statement:
// shadcn's CLI drops it when web's registry installs this file.)
//
// The A2UI v1.0 adapter for Ouro's composed UI (src/composed.mts): it reads an A2UI catalog into Ouro's, validates an A2UI
// message stream, resolves it into Ouro's composed tree, and wraps a press in A2UI's action message. Everything that is
// not A2UI's (the components, the consent rules, the tree) is composed.mts's, so dropping A2UI drops this file and
// nothing else. Decisions: docs/decisions/2026-11-14-composed-ui-own-tree.md, 2026-11-13-a2ui-catalog.md. Guide:
// docs/guides/a2ui.md.
//
// It imports only composed.mts and mcp-app.mts, so it runs in a browser, a server or a test beside them. Apps vendor it
// from a release as `ouro-a2ui.mts`, beside `ouro-composed.mts` and `ouro-mcp-app.mts`; `a2ui-catalog.mts` writes the
// catalogs.

import {
  ACTION_BUTTON,
  actionButtonProps,
  agentPressProblem,
  asText,
  COMPONENTS,
  getPointer,
  INPUT_COMPONENTS,
  isBinding,
  isDataPointer,
  isObj,
  localComponentProblems,
  isSafePointer,
  nameFault,
  own,
  personPress,
  setPointer,
  tooNested,
  tooNestedAt,
  validateTree,
  writeTooNested,
  type Catalog,
  type CatalogAction,
  type ComponentSpec,
  type ComposedNode,
  type Json,
  type Obj,
  type PressOrigin,
  type Refusal,
  type ResolveOptions,
} from "./ouro-composed.mts";

export {
  ACTION_BUTTON,
  actionButtonProps,
  asText,
  COMPONENTS,
  getPointer,
  INPUT_COMPONENTS,
  isBinding,
  localComponentProblems,
  MAX_NESTING,
  PRESS_ORIGINS,
  pressOf,
  resolveButton,
  setPointer,
  type CatalogAction,
  type ComponentSpec,
  type Consent,
  type Json,
  type LabelContext,
  type Obj,
  type Press,
  type PressOrigin,
  type Prop,
  type PropKind,
  type Refusal,
  type ResolveOptions,
} from "./ouro-composed.mts";
export { MCP_APP_MIME, mcpAppResource, mcpAppToolMeta } from "./ouro-mcp-app.mts";

/** Ouro HX's catalog id; an app's catalog, with its actions, takes its own. */
export const HX_CATALOG_ID = "https://ui.ouroboros.bot/a2ui/v1/catalog.json";
/** The catalog-scope extension key that carries what each action's button does. */
export const EXTENSION = "bot_ouroboros_hx";
/** The action-egress extension key on every A2UI `action` a composed button sends. */
export const ACTION_EXTENSION = "bot_ouroboros_action";

// Windows' and Android's kits have the same three limits, with the same words (ourostack/ouro-ui-windows#22 and #25,
// ourostack/ouro-ui-android#17), so they and this adapter refuse the same streams (ouro-ui-core#100). A stream nested
// past MAX_NESTING (composed.mts) is refused before any of them is counted.

/**
 * How many components deep a surface's tree may go. A stream names children by id, so no JSON nesting limit bounds the
 * tree's depth. validateMessages counts it on its walk from root, where it first meets each component, as the kits
 * count; resolveSurface counts it in the tree it resolves, where a child two components share sits under each of them
 * and can go deeper (ouro-ui-core#204). Past it, a stream is refused, so neither a long chain nor a shared child can
 * exhaust the stack.
 */
export const MAX_DEPTH = 24;

/** The problem at the first component past MAX_DEPTH, in the words the kits share. */
const deepAt = (id: string) => `The tree is more than ${MAX_DEPTH} components deep at ${id}; nest less.`;

/**
 * How many nodes one surface may resolve to. A child that components share, or a template over a list, resolves once
 * for each place it appears; a surface past it is refused, so no stream can exhaust memory or hang the screen.
 */
export const MAX_NODES = 5000;

/**
 * How much one surface may copy out of its data model and its messages. Each value a node shows or sends costs one, a
 * text one more per character, a list one more per item, and an object one more per key and per character of the key;
 * each item and each key's value then costs its own. A value bound to the data is copied into every node that shows
 * it, so a template over a long list multiplies it; a surface past it is refused, so no stream can exhaust memory.
 */
export const MAX_SIZE = 1_000_000;

// ---------------------------------------------------------------------------------------------------------------
// Reading a catalog back (renderers and the validator take the JSON, not the action set)
// ---------------------------------------------------------------------------------------------------------------

/** An A2UI catalog read back: Ouro's own catalog (composed.mts). */
export type LoadedCatalog = Catalog;

/** Reads a catalog this file wrote. Its component specs are HX's, or the app's own that the catalog declares and `localComponentProblems` accepts, so a hand-edited catalog can't widen HX's. */
export function loadCatalog(cat: unknown): LoadedCatalog {
  const c = cat as { catalogId?: unknown; components?: Record<string, unknown>; metadata?: { extensions?: Record<string, { actions?: Record<string, CatalogAction>; components?: Record<string, ComponentSpec> }> } };
  if (!c || typeof c.catalogId !== "string" || !c.components) throw new Error("not an A2UI catalog: it has no catalogId or components. Fix: pass a catalog ouro-a2ui wrote.");
  const ext = c.metadata?.extensions?.[EXTENSION];
  const actions = ext?.actions ?? {};
  const local = ext?.components ?? {};
  const bad = localComponentProblems(local);
  if (bad.length) throw new Error(`catalog ${c.catalogId}: ${bad.join(" ")} Fix: regenerate it with ouro-a2ui catalog.`);
  // An action's label names its button and its confirm sheet, and a field's label names its row: each is a well-formed
  // name (Ouro HX's accessible-name rule), as defineAction already holds the declarations a catalog is generated from.
  for (const [id, a] of Object.entries(actions)) {
    const labels: [string, unknown][] = [[`${id}'s label`, a?.label], ...Object.entries(a?.input ?? {}).map(([k, f]): [string, unknown] => [`${id}'s input ${k}'s label`, f?.label])];
    for (const [what, label] of labels) {
      const fault = nameFault(label);
      if (fault) throw new Error(`catalog ${c.catalogId}: ${what} ${fault}`);
    }
  }
  const components: Record<string, ComponentSpec> = {};
  for (const name of Object.keys(c.components)) {
    const spec = name === "ActionButton" ? ACTION_BUTTON : (own(COMPONENTS, name) ?? own(local, name));
    if (!spec) throw new Error(`catalog ${c.catalogId}: component ${name} is not Ouro HX's, and the catalog doesn't declare it as the app's own. Fix: regenerate it with ouro-a2ui catalog.`);
    components[name] = spec;
  }
  return { catalogId: c.catalogId, components, actions };
}

// ---------------------------------------------------------------------------------------------------------------
// The validator
// ---------------------------------------------------------------------------------------------------------------

/** A problem in A2UI's standard validation error format, plus the typed refusal when one applies. */
export interface Problem {
  code: "VALIDATION_FAILED" | "INVALID_FUNCTION_CALL" | "INTEGRITY_ERROR";
  surfaceId?: string;
  functionCallId?: string;
  /** A JSON pointer into the message stream, such as /2/updateComponents/components/0/text. */
  path: string;
  message: string;
  refusal?: Refusal;
}

const IDENT = /^[\p{XID_Start}_][\p{XID_Continue}]*$/u;
const isCall = (v: unknown) => isObj(v) && "@call" in v;
const MESSAGE_KEYS = ["createSurface", "updateComponents", "updateDataModel", "deleteSurface", "callRendererFunction", "agentFunctionResponse"];

/** Why an agent can't press a button through the screen: the message for a `callRendererFunction`. */
export const functionCallProblem = (cat: LoadedCatalog, name: unknown): { message: string; refusal?: Refusal } => agentPressProblem(cat, name);

interface Walk {
  cat: LoadedCatalog;
  problems: Problem[];
  surfaceId: string;
}

function checkDynamic(w: Walk, v: unknown, kind: "string" | "strings" | "boolean" | "value", path: string): void {
  if (isCall(v)) {
    w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path, message: "This catalog has no functions; bind to the data model with {\"@path\"} or give the value." });
    return;
  }
  if (isBinding(v)) return;
  const ok =
    kind === "string" ? typeof v === "string"
    : kind === "boolean" ? typeof v === "boolean"
    : kind === "strings" ? Array.isArray(v) && v.every((s) => typeof s === "string")
    : v !== undefined && !(isObj(v) && Object.keys(v).some((k) => k.startsWith("@")));
  if (!ok) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path, message: `Expected ${kind === "strings" ? "a list of strings" : kind === "value" ? "a value" : `a ${kind}`} or {"@path"}, got ${JSON.stringify(v)}.` });
}

function checkInput(w: Walk, action: CatalogAction, id: string, input: unknown, path: string): void {
  if (action.personOnly) {
    if (input !== undefined && !(isObj(input) && Object.keys(input).length === 0)) {
      w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path, message: action.personOnly.refusal.summary, refusal: action.personOnly.refusal });
    }
    return;
  }
  if (input !== undefined && !isObj(input)) {
    w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path, message: "input is an object of field values." });
    return;
  }
  const given = (input ?? {}) as Record<string, unknown>;
  for (const [name, v] of Object.entries(given)) {
    const f = own(action.input, name);
    const at = `${path}/${name}`;
    if (!f) {
      w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: at, message: `${id} has no input ${name}; its fields are ${Object.keys(action.input).join(", ") || "none"}.` });
      continue;
    }
    if (isCall(v)) checkDynamic(w, v, "value", at);
    if (isBinding(v) || isCall(v)) continue;
    const ok = f.kind === "string" ? typeof v === "string" : f.kind === "boolean" ? typeof v === "boolean" : f.kind === "enum" ? typeof v === "string" && (f.values ?? []).includes(v) : typeof v === "number" && (f.kind === "number" || Number.isInteger(v));
    if (!ok) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: at, message: `${f.label} is ${f.kind === "enum" ? `one of ${(f.values ?? []).join(", ")}` : f.kind === "integer" ? "an integer" : `a ${f.kind}`}, got ${JSON.stringify(v)}.` });
  }
  for (const [name, f] of Object.entries(action.input)) {
    // `in` would find a required field named constructor or toString on every object (ouro-ui-core#90).
    if (!f.optional && !Object.hasOwn(given, name)) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path, message: `${id} needs ${name} (${f.label}) prepared before the person can press it.` });
  }
}

/** Every pointer a component names (a binding or a template's path) that would reach an object's prototype. */
function unsafePointers(w: Walk, v: unknown, path: string): void {
  if (Array.isArray(v)) return v.forEach((x, i) => unsafePointers(w, x, `${path}/${i}`));
  if (!isObj(v)) return;
  const pointer = isBinding(v) ? v["@path"] : typeof v.componentId === "string" && typeof v.path === "string" ? v.path : undefined;
  if (pointer !== undefined && !isSafePointer(pointer)) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path, message: `${JSON.stringify(pointer)} points into the data model, never through __proto__, constructor or prototype.` });
  for (const [k, x] of Object.entries(v)) unsafePointers(w, x, `${path}/${k}`);
}

function checkComponent(w: Walk, comp: unknown, path: string, refs: Map<string, string>, ids: Set<string>): void {
  unsafePointers(w, comp, path);
  if (!isObj(comp)) {
    w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path, message: "A component is an object with id and component." });
    return;
  }
  const { id, component } = comp;
  if (typeof id !== "string" || !IDENT.test(id)) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: `${path}/id`, message: `id ${JSON.stringify(id)} is not an identifier: letters, digits and _, not starting with a digit (user_card, not user-card).` });
  else ids.add(id);
  const spec = typeof component === "string" ? own(w.cat.components, component) : undefined;
  if (!spec) {
    w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: `${path}/component`, message: `${JSON.stringify(component)} is not in this catalog; use one of ${Object.keys(w.cat.components).join(", ")}.` });
    return;
  }
  if ("@catalogId" in comp && comp["@catalogId"] !== w.cat.catalogId) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: `${path}/@catalogId`, message: `This renderer has only the catalog ${w.cat.catalogId}.` });
  for (const key of Object.keys(comp)) {
    if (key === "id" || key === "component" || key === "@catalogId" || key === "@metadata" || key === "@accessibility") continue;
    if (!Object.hasOwn(spec.props, key)) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: `${path}/${key}`, message: `${component} has no ${key}${Object.keys(spec.props).length ? `; its props are ${Object.keys(spec.props).join(", ")}` : ""}.` });
  }
  if (isObj(comp["@accessibility"])) {
    for (const [k, v] of Object.entries(comp["@accessibility"])) {
      if (k === "label" || k === "description") checkDynamic(w, v, "string", `${path}/@accessibility/${k}`);
      else if (k === "hidden") checkDynamic(w, v, "boolean", `${path}/@accessibility/${k}`);
    }
  }
  for (const [key, p] of Object.entries(spec.props)) {
    const v = comp[key];
    const at = `${path}/${key}`;
    if (v === undefined) {
      if (p.required) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: at, message: `${component} needs ${key}: ${p.description}` });
      continue;
    }
    const t = p.type;
    switch (t.kind) {
      case "string":
      case "strings":
      case "boolean":
        checkDynamic(w, v, t.kind, at);
        break;
      case "enum":
        if (typeof v !== "string" || !t.values.includes(v)) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: at, message: `${key} is one of ${t.values.join(", ")}, got ${JSON.stringify(v)}.` });
        break;
      case "level":
        if (v !== 1 && v !== 2 && v !== 3) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: at, message: `level is 1, 2 or 3, got ${JSON.stringify(v)}.` });
        break;
      case "children":
        if (Array.isArray(v)) v.forEach((c, i) => (typeof c === "string" ? refs.set(c, `${at}/${i}`) : w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: `${at}/${i}`, message: "A child is a component id." })));
        else if (isObj(v) && typeof v.componentId === "string" && typeof v.path === "string" && Object.keys(v).length === 2) refs.set(v.componentId, `${at}/componentId`);
        else w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: at, message: "children is a list of component ids, or a template { componentId, path }." });
        break;
      case "terms":
        if (isBinding(v)) break;
        if (!Array.isArray(v)) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: at, message: "items is a list of { term, detail }, or {\"@path\"} to one." });
        else
          v.forEach((it, i) => {
            if (!isObj(it) || Object.keys(it).some((k) => k !== "term" && k !== "detail")) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: `${at}/${i}`, message: "Each item is { term, detail }." });
            else
              for (const k of ["term", "detail"]) {
                if (it[k] === undefined) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: `${at}/${i}/${k}`, message: `Each item needs ${k}.` });
                else checkDynamic(w, it[k], "string", `${at}/${i}/${k}`);
              }
          });
        break;
      case "path":
        if (!isBinding(v)) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: at, message: `${key} is {"@path": "/..."}: where the person's answer goes in the data model.` });
        break;
      case "action":
        if (typeof v !== "string" || !own(w.cat.actions, v)) w.problems.push({ code: "VALIDATION_FAILED", surfaceId: w.surfaceId, path: at, message: `${JSON.stringify(v)} is not one of the app's actions: ${Object.keys(w.cat.actions).join(", ")}.` });
        break;
      case "input":
        break;
    }
  }
  if (component === "ActionButton" && typeof comp.action === "string" && own(w.cat.actions, comp.action)) checkInput(w, own(w.cat.actions, comp.action)!, comp.action, comp.input, `${path}/input`);
}

/**
 * Every problem in a stream of A2UI messages against a catalog: the envelope, each component and its props, every
 * child id resolving, one root per surface, no cycles, and the action rules; then, for a stream that has none, every
 * problem the composed tree's validator finds in the tree each surface resolves to, such as a name bound to data that
 * isn't one (Ouro HX's accessible-name rule). An empty list means it renders.
 */
export function validateMessages(catalogJson: unknown, messages: unknown): Problem[] {
  const cat = loadCatalog(catalogJson);
  const problems: Problem[] = [];
  if (!Array.isArray(messages)) return [{ code: "VALIDATION_FAILED", path: "", message: "Send a list of A2UI messages." }];
  // Checked first, without recursion, so no walk below can exhaust the stack (ouro-ui-core#205).
  const nested = tooNestedAt(messages);
  if (nested !== undefined) return [{ code: "VALIDATION_FAILED", ...tooNested(nested) }];
  const surfaces = new Map<string, Map<string, { comp: Record<string, unknown>; path: string }>>();
  messages.forEach((m, i) => {
    const at = `/${i}`;
    if (!isObj(m) || m.version !== A2UI_VERSION) {
      problems.push({ code: "VALIDATION_FAILED", path: `${at}/version`, message: `Every message has "version": "${A2UI_VERSION}".` });
      return;
    }
    const keys = Object.keys(m).filter((k) => k !== "version");
    const key = keys[0];
    if (keys.length !== 1 || !key || !MESSAGE_KEYS.includes(key)) {
      problems.push({ code: "VALIDATION_FAILED", path: at, message: `A message has exactly one of ${MESSAGE_KEYS.join(", ")}.` });
      return;
    }
    const body = m[key];
    if (!isObj(body)) {
      problems.push({ code: "VALIDATION_FAILED", path: `${at}/${key}`, message: `${key} is an object.` });
      return;
    }
    if (key === "callRendererFunction") {
      const call = isObj(body.callFunction) ? body.callFunction["@call"] : undefined;
      const p = functionCallProblem(cat, call);
      problems.push({ code: "INVALID_FUNCTION_CALL", functionCallId: typeof body.functionCallId === "string" ? body.functionCallId : "", path: `${at}/callRendererFunction/callFunction`, message: p.message, ...(p.refusal ? { refusal: p.refusal } : {}) });
      return;
    }
    if (key === "agentFunctionResponse") {
      problems.push({ code: "INVALID_FUNCTION_CALL", path: `${at}/agentFunctionResponse`, message: "This catalog's renderers call no agent functions, so there is nothing to answer." });
      return;
    }
    const surfaceId = body.surfaceId;
    if (typeof surfaceId !== "string" || surfaceId === "") {
      problems.push({ code: "VALIDATION_FAILED", path: `${at}/${key}/surfaceId`, message: "surfaceId is a non-empty string." });
      return;
    }
    const w: Walk = { cat, problems, surfaceId };
    if (key === "createSurface") {
      if (surfaces.has(surfaceId)) problems.push({ code: "INTEGRITY_ERROR", surfaceId, path: `${at}/createSurface/surfaceId`, message: `Surface ${surfaceId} already exists; delete it first or use another id.` });
      if (body.catalogId !== cat.catalogId) problems.push({ code: "VALIDATION_FAILED", surfaceId, path: `${at}/createSurface/catalogId`, message: `catalogId is ${cat.catalogId}.` });
      if ("theme" in body) problems.push({ code: "VALIDATION_FAILED", surfaceId, path: `${at}/createSurface/theme`, message: "A2UI v1.0 has no theme; the app's HX theme styles the surface." });
      if ("dataModel" in body && !isObj(body.dataModel)) problems.push({ code: "VALIDATION_FAILED", surfaceId, path: `${at}/createSurface/dataModel`, message: "dataModel is an object." });
      surfaces.set(surfaceId, new Map());
    } else if (!surfaces.has(surfaceId)) {
      problems.push({ code: "VALIDATION_FAILED", surfaceId, path: `${at}/${key}/surfaceId`, message: `Create surface ${surfaceId} before ${key}.` });
      return;
    }
    if (key === "deleteSurface") {
      surfaces.delete(surfaceId);
      return;
    }
    if (key === "updateDataModel") {
      const pointer = body.path === undefined ? "" : body.path;
      if (typeof pointer !== "string" || (pointer !== "" && !isDataPointer(pointer))) problems.push({ code: "VALIDATION_FAILED", surfaceId, path: `${at}/updateDataModel/path`, message: "path is a JSON pointer starting with /." });
      else if ("value" in body) {
        // The value lands one level deeper for each segment of its pointer, so the data model stays within MAX_NESTING.
        const deep = writeTooNested(pointer, body.value, `${at}/updateDataModel/path`, `${at}/updateDataModel/value`);
        if (deep) problems.push({ code: "VALIDATION_FAILED", surfaceId, ...deep });
      }
      if (!("value" in body)) problems.push({ code: "VALIDATION_FAILED", surfaceId, path: `${at}/updateDataModel/value`, message: "updateDataModel needs value (null deletes)." });
      return;
    }
    const list = body.components;
    if (list === undefined && key === "createSurface") return;
    if (!Array.isArray(list)) {
      problems.push({ code: "VALIDATION_FAILED", surfaceId, path: `${at}/${key}/components`, message: "components is a list." });
      return;
    }
    const byId = surfaces.get(surfaceId)!;
    list.forEach((c, j) => {
      const cpath = `${at}/${key}/components/${j}`;
      const ids = new Set<string>();
      checkComponent(w, c, cpath, new Map(), ids);
      if (isObj(c) && typeof c.id === "string") byId.set(c.id, { comp: c, path: cpath });
    });
  });
  // The tree each surface ends with: every child resolves, one root, no cycles.
  for (const [surfaceId, byId] of surfaces) {
    if (byId.size === 0) continue;
    if (!byId.has("root")) problems.push({ code: "VALIDATION_FAILED", surfaceId, path: "", message: "One component must have id root; it is what the surface shows." });
    for (const { comp, path } of byId.values()) {
      for (const [child, at] of childRefs(comp, path)) {
        if (!byId.has(child)) problems.push({ code: "VALIDATION_FAILED", surfaceId, path: at, message: `No component has id ${child}.` });
        if (child === "root") problems.push({ code: "VALIDATION_FAILED", surfaceId, path: at, message: "root can't be a child." });
      }
    }
    const seen = new Set<string>();
    let deep = false;
    const visit = (id: string, stack: string[]): void => {
      if (stack.includes(id)) {
        problems.push({ code: "VALIDATION_FAILED", surfaceId, path: byId.get(id)!.path, message: `The tree loops: ${[...stack, id].join(" > ")}.` });
        return;
      }
      if (seen.has(id) || !byId.has(id)) return;
      // The first component past MAX_DEPTH is reported, once a surface, and the walk goes no deeper.
      if (stack.length >= MAX_DEPTH) {
        if (!deep) problems.push({ code: "VALIDATION_FAILED", surfaceId, path: byId.get(id)!.path, message: deepAt(id) });
        deep = true;
        return;
      }
      for (const [child] of childRefs(byId.get(id)!.comp, "")) visit(child, [...stack, id]);
      seen.add(id);
    };
    if (byId.has("root")) visit("root", []);
  }
  if (problems.length) return problems;
  // The tree each surface resolves to, with the data as the stream leaves it, passes the composed tree's own validator,
  // so a name bound to the data meets Ouro HX's accessible-name rule (name.well-formed) as a written one does.
  for (const [surfaceId, s] of applyMessages(messages)) {
    const byId = surfaces.get(surfaceId);
    let tree: Resolved | null;
    try {
      tree = resolveSurface(catalogJson, s);
    } catch (e) {
      // A child two components share resolves under each, so the resolved tree can go deeper than the walk above counts.
      if (e instanceof TooDeep) problems.push({ code: "VALIDATION_FAILED", surfaceId, path: byId?.get(e.id)?.path ?? "", message: e.message });
      else if (e instanceof TooBig) problems.push({ code: "VALIDATION_FAILED", surfaceId, path: "", message: `Surface ${surfaceId} ${e.rest}` });
      else throw e;
      continue;
    }
    if (!tree || !byId) continue;
    for (const p of validateTree(cat, tree)) problems.push({ code: "VALIDATION_FAILED", surfaceId, path: streamPath(tree, p.path, byId), message: p.message, ...(p.refusal ? { refusal: p.refusal } : {}) });
  }
  return problems;
}

/** Where a problem in a resolved tree sits in the stream: the component its node came from, then the prop's own key. */
function streamPath(tree: Resolved, treePath: string, byId: Map<string, { path: string }>): string {
  const cut = treePath.indexOf("/props/");
  let node: Resolved | undefined = tree;
  for (const m of (cut < 0 ? treePath : treePath.slice(0, cut)).matchAll(/\/children\/(\d+)/g)) node = node?.children[Number(m[1])];
  const at = node === undefined ? undefined : byId.get(node.id)?.path;
  if (at === undefined) return "";
  return cut < 0 ? at : `${at}/${treePath.slice(cut + "/props/".length).replace(/^@label/, "@accessibility/label")}`;
}

function childRefs(comp: Record<string, unknown>, path: string): [string, string][] {
  const out: [string, string][] = [];
  const v = comp.children;
  if (Array.isArray(v)) v.forEach((c, i) => typeof c === "string" && out.push([c, `${path}/children/${i}`]));
  else if (isObj(v) && typeof v.componentId === "string") out.push([v.componentId, `${path}/children/componentId`]);
  return out;
}

// ---------------------------------------------------------------------------------------------------------------
// The reference resolver: what every renderer must show
// ---------------------------------------------------------------------------------------------------------------

/** A resolved node is a node of Ouro's composed tree (composed.mts); A2UI's sourceComponentId is its id. */
export type Resolved = ComposedNode;

interface Surface {
  catalogId: string;
  components: Map<string, Record<string, unknown>>;
  data: Json;
}

/** Applies a stream to surfaces. Throws on a stream the validator would reject; validate first. */
export function applyMessages(messages: readonly unknown[], surfaces = new Map<string, Surface>()): Map<string, Surface> {
  for (const m of messages as Record<string, Record<string, unknown>>[]) {
    if (m.createSurface) {
      const b = m.createSurface;
      const s: Surface = { catalogId: String(b.catalogId), components: new Map(), data: (b.dataModel as Json) ?? {} };
      for (const c of (b.components as Record<string, unknown>[]) ?? []) s.components.set(String(c.id), c);
      surfaces.set(String(b.surfaceId), s);
    } else if (m.updateComponents) {
      const s = surfaces.get(String(m.updateComponents.surfaceId))!;
      for (const c of m.updateComponents.components as Record<string, unknown>[]) s.components.set(String(c.id), c);
    } else if (m.updateDataModel) {
      const s = surfaces.get(String(m.updateDataModel.surfaceId))!;
      s.data = setPointer(s.data, String(m.updateDataModel.path ?? "/"), m.updateDataModel.value as Json);
    } else if (m.deleteSurface) surfaces.delete(String(m.deleteSurface.surfaceId));
  }
  return surfaces;
}

/** Resolves a pointer in a scope: absolute from the root, relative from the template item's path. */
const scoped = (scope: string, p: string) => (p.startsWith("/") ? p : p === "" ? scope : `${scope}/${p}`);

function resolveValue(data: Json, scope: string, v: unknown): Json | undefined {
  if (isBinding(v)) return getPointer(data, scoped(scope, v["@path"]));
  return v as Json;
}

/** A surface past MAX_NODES or MAX_SIZE; `rest` follows "Surface <id>" in the problem validateMessages reports. */
class TooBig extends Error {
  readonly rest: string;
  constructor(rest: string) {
    super(`A surface ${rest}`);
    this.rest = rest;
  }
}

/** A surface that resolves deeper than MAX_DEPTH; `id` is the first component past it. */
class TooDeep extends Error {
  readonly id: string;
  constructor(id: string) {
    super(deepAt(id));
    this.id = id;
  }
}

/**
 * One surface as every renderer must show it, from a stream validateMessages accepts: it recurses once per level of the
 * tree. Throws, as validateMessages reports, when the surface resolves more than MAX_DEPTH components deep, to more than
 * MAX_NODES nodes or copies more than MAX_SIZE of data, so even a stream nobody validated can't exhaust the stack or
 * memory.
 */
export function resolveSurface(catalogJson: unknown, surface: Surface, options: ResolveOptions = {}): Resolved | null {
  const cat = loadCatalog(catalogJson);
  const root = surface.components.get("root");
  if (!root) return null;
  let nodes = 0;
  let left = MAX_SIZE;
  const spend = (cost: number): void => {
    left -= cost;
    if (left < 0) throw new TooBig(`resolves to more than ${MAX_SIZE} characters of data; show less of it, or fewer list items.`);
  };
  // A value the tree copies, charged before it is copied; the walk stops as soon as the budget runs out.
  const take = <T,>(v: T): T => {
    const todo: unknown[] = [v];
    while (todo.length) {
      const x = todo.pop();
      spend(1);
      if (typeof x === "string") spend(x.length);
      else if (Array.isArray(x)) {
        spend(x.length);
        for (const y of x) todo.push(y);
      } else if (isObj(x)) {
        for (const [k, y] of Object.entries(x)) {
          spend(k.length + 1);
          todo.push(y);
        }
      }
    }
    return v;
  };
  // `depth` counts the node itself, so root is 1 and the first node past MAX_DEPTH is refused before it resolves.
  const node = (comp: Record<string, unknown>, scope: string, depth: number): Resolved => {
    if (depth > MAX_DEPTH) throw new TooDeep(String(comp.id));
    if (++nodes > MAX_NODES) throw new TooBig(`resolves to more than ${MAX_NODES} components; show fewer, or fewer list items.`);
    const name = String(comp.component);
    const spec = cat.components[name]!;
    const props: Obj = {};
    const children: Resolved[] = [];
    for (const [key, p] of Object.entries(spec.props)) {
      const raw = comp[key];
      const t = p.type;
      switch (t.kind) {
        case "string":
          if (raw !== undefined) props[key] = asText(take(resolveValue(surface.data, scope, raw)));
          else if (p.required) props[key] = "";
          break;
        case "strings": {
          const v = take(resolveValue(surface.data, scope, raw));
          props[key] = Array.isArray(v) ? v.map((x) => asText(x)) : [];
          break;
        }
        case "boolean": {
          const v = raw === undefined ? t.default : resolveValue(surface.data, scope, raw);
          props[key] = v === true;
          break;
        }
        case "enum":
          props[key] = typeof raw === "string" ? raw : t.default;
          break;
        case "level":
          props[key] = typeof raw === "number" ? raw : t.default;
          break;
        case "terms": {
          const v = take(resolveValue(surface.data, scope, raw));
          const base = isBinding(raw) ? scoped(scope, raw["@path"]) : scope;
          props[key] = Array.isArray(v)
            ? v.map((it, i) => ({
                term: asText(take(resolveValue(surface.data, isBinding(raw) ? `${base}/${i}` : scope, isObj(it) ? it.term : undefined))),
                detail: asText(take(resolveValue(surface.data, isBinding(raw) ? `${base}/${i}` : scope, isObj(it) ? it.detail : undefined))),
              }))
            : [];
          break;
        }
        case "children": {
          if (Array.isArray(raw)) {
            for (const id of raw) {
              const c = surface.components.get(String(id));
              if (c) children.push(node(c, scope, depth + 1));
            }
          } else if (isObj(raw)) {
            const base = scoped(scope, String(raw.path));
            const list = getPointer(surface.data, base);
            const tpl = surface.components.get(String(raw.componentId));
            if (Array.isArray(list) && tpl) list.forEach((_, i) => children.push(node(tpl, `${base}/${i}`, depth + 1)));
          }
          break;
        }
        case "path":
          props[key] = isBinding(raw) ? absolute(scoped(scope, raw["@path"])) : "";
          break;
        case "action":
        case "input":
          break;
      }
    }
    if (name === "ActionButton") {
      // Bindings stay bindings here; once the tree is whole, live() reads those no field writes and adds the catalog's props.
      const id = String(comp.action);
      // Object.fromEntries keeps a key named __proto__ as a field the validator sees, where assigning it would set the
      // input's prototype (ouro-ui-core#90).
      const given = !cat.actions[id]!.personOnly && isObj(comp.input) ? Object.entries(comp.input) : [];
      const input: Obj = Object.fromEntries(given.map(([k, v]) => [k, isBinding(v) ? { "@path": absolute(scoped(scope, v["@path"])) } : take((v as Json) ?? null)]));
      Object.assign(props, { action: id, input });
    }
    if (isObj(comp["@accessibility"]) && comp["@accessibility"].label !== undefined) props["@label"] = asText(take(resolveValue(surface.data, scope, comp["@accessibility"].label)));
    return { id: String(comp.id), component: name, props, children };
  };
  return live(cat, node(root, "", 1), surface.data, options, take);
}

/** A pointer that starts at the data model's root. */
const absolute = (p: string) => (p.startsWith("/") ? p : `/${p}`);

/**
 * The tree with each button input bound to a path no field writes read from the data now, as before fields existed;
 * one bound to a field the person fills in stays bound, so a press sends their answer (composed.mts resolveButton).
 */
function live(cat: Catalog, tree: Resolved, data: Json, options: ResolveOptions, take: <T>(v: T) => T): Resolved {
  const written = new Set<string>();
  const collect = (n: Resolved): void => {
    if (INPUT_COMPONENTS.includes(n.component) && typeof n.props.value === "string") written.add(n.props.value);
    n.children.forEach(collect);
  };
  collect(tree);
  const fix = (n: Resolved): Resolved => {
    const children = n.children.map(fix);
    if (n.component !== "ActionButton" || !isObj(n.props.input)) return { ...n, children };
    const { action, input: prepared, "@label": label, ...rest } = n.props;
    // A value read from the data is a value: one shaped like a binding is sent as its text, never followed.
    const read = (p: string): Json => {
      const v = take(getPointer(data, p)) ?? null;
      return isBinding(v) ? asText(v) : v;
    };
    const input: Obj = Object.fromEntries(Object.entries(prepared as Obj).map(([k, v]) => [k, isBinding(v) && !written.has(v["@path"]) ? read(v["@path"]) : v]));
    // The catalog's props, computed once per button, so the app's label resolver is asked once per field.
    const props: Obj = { ...rest, ...actionButtonProps(cat, String(action), input, options), ...(label !== undefined ? { "@label": label } : {}) };
    return { ...n, props, children };
  };
  return fix(tree);
}

/** Every surface a stream leaves, resolved; the validator's problems instead when it has any. */
export function resolveMessages(catalogJson: unknown, messages: readonly unknown[], options: ResolveOptions = {}): { surfaces: Record<string, Resolved | null> } | { problems: Problem[] } {
  const problems = validateMessages(catalogJson, messages);
  if (problems.length) return { problems };
  const surfaces: Record<string, Resolved | null> = {};
  for (const [id, s] of applyMessages(messages)) surfaces[id] = resolveSurface(catalogJson, s, options);
  return { surfaces };
}

/**
 * The A2UI `action` message a composed button sends when the person presses it (after confirming, for a
 * consequential one). A person-only button never sends one: it hands the person to the app's own screen. `origin`, how
 * the press arrived, rides in Ouro's extension beside the consent, for the app's record of the call.
 */
export function actionMessage(args: { surfaceId: string; sourceComponentId: string; button: Resolved; timestamp: string; confirmed?: boolean; origin?: PressOrigin }): Obj {
  const press = personPress(args.button, args.confirmed, undefined, args.origin);
  return {
    version: A2UI_VERSION,
    action: {
      name: press.action,
      surfaceId: args.surfaceId,
      sourceComponentId: args.sourceComponentId,
      timestamp: args.timestamp,
      userMessage: press.label,
      context: press.input,
      metadata: { extensions: { [ACTION_EXTENSION]: { consent: press.consent, by: press.by, ...(press.confirmed ? { confirmed: true } : {}), ...(press.origin ? { origin: press.origin } : {}) } } },
    },
  };
}

// ---------------------------------------------------------------------------------------------------------------
// MCP Apps: a tool result that carries an A2UI stream (src/mcp-app.mts carries Ouro's tree itself)
// ---------------------------------------------------------------------------------------------------------------

/**
 * A tool result carrying A2UI messages: `content` is the text an agent and a text-only host read, and
 * `structuredContent.a2ui` the surface the view renders. Throws, with the problems, when the messages don't validate.
 */
export function mcpAppToolResult(args: { text: string; catalog: unknown; messages: readonly unknown[] }) {
  const problems = validateMessages(args.catalog, args.messages);
  if (problems.length) throw new Error(`the A2UI messages don't validate: ${problems.map((p) => `${p.path} ${p.message}`).join("; ")}`);
  return {
    content: [{ type: "text" as const, text: args.text }],
    structuredContent: { a2ui: { version: A2UI_VERSION, catalogId: loadCatalog(args.catalog).catalogId, messages: args.messages as Json[] } },
  };
}

