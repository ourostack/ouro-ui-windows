// Ouro HX's theme rule: a theme changes how a component looks, never what it is. In every theme, in light and in dark,
// and with increased contrast, each spec case reads the same accessibility tree: the same roles, names, states, actions
// and focus order, node for node. The rule's page is standard/hx/same-tree.md and its claim is `theme.same-tree` in
// standard/hx/components.claims.json; standard/hx/same-tree.cases.json holds the cases every kit's copy passes.
//
// It imports nothing, and ships as dist/hx/ouro-same-tree.mts for kits and apps to vendor. A kit in another language
// ports it and passes the cases.

/** Ouro HX's themes, in core's order (src/tokens.mts's THEMES; test/same-tree.test.mts keeps them equal). */
export const SAME_TREE_THEMES = ["pearl", "abyss", "brass", "chart", "cookbook", "coral"] as const;

/**
 * The settings a kit reads each case's tree under: every theme in light and in dark, then Pearl in light and in dark
 * with the platform's increased-contrast setting on. The first, Pearl in light, is the base every other is compared with.
 */
export const SAME_TREE_SETTINGS = [
  "pearl-light",
  "pearl-dark",
  "abyss-light",
  "abyss-dark",
  "brass-light",
  "brass-dark",
  "chart-light",
  "chart-dark",
  "cookbook-light",
  "cookbook-dark",
  "coral-light",
  "coral-dark",
  "pearl-light-contrast",
  "pearl-dark-contrast",
] as const;

/** One node of the tree a kit reads for a case, in the kit's own words for roles, states and actions. */
export interface TreeNode {
  /** What the node is, such as a button, a heading or a checkbox. */
  role: string;
  /** Its accessible name: the words a screen reader speaks for it. Compared exactly. */
  name: string;
  /** What it reports about itself, such as checked, disabled, expanded, selected or a value. Compared as a set. */
  states?: readonly string[];
  /** What a person or an agent can do to it, such as press, toggle, increment or dismiss. Compared in order, since a screen reader lists them in order. */
  actions?: readonly string[];
  /** Its place in the focus order, from 1, when keyboard focus can reach it. */
  focus?: number;
  children?: readonly TreeNode[];
}

/** A case's tree under each setting it was read under: the nodes at its top, keyed by setting. */
export type TreeReadings = Readonly<Record<string, readonly TreeNode[] | undefined>>;

/** What can differ, in the order a node's fields are compared. `reading` is a setting with no reading at all, and `node` a place only one tree has a node at. */
export type TreeField = "reading" | "node" | "role" | "name" | "states" | "actions" | "focus";

/** One way a setting's tree differs from the base's, Pearl in light. */
export interface TreeDifference {
  setting: string;
  /** Where: each node's index among its siblings from the top, counted from 0, so [0, 2] is the first top node's third child. Empty for a missing reading. */
  path: number[];
  field: TreeField;
}

/** One case of standard/hx/same-tree.cases.json. */
export interface SameTreeCase {
  why: string;
  /** The tree every setting reads, but for those in `changes` and `missing`. */
  tree: readonly TreeNode[];
  /** The tree a setting reads instead. A setting that isn't in SAME_TREE_SETTINGS is one more reading. */
  changes?: Readonly<Record<string, readonly TreeNode[]>>;
  /** The settings with no reading. */
  missing?: readonly string[];
  /** What treeDifferences gives for the case's readings, in order. */
  differences: readonly TreeDifference[];
}

/** A case's readings: its tree under every setting in SAME_TREE_SETTINGS, except that a missing setting has none and a changed one reads its change, and then any other setting the case changes. */
export function caseReadings(c: SameTreeCase): TreeReadings {
  const required: readonly string[] = SAME_TREE_SETTINGS;
  const readings: Record<string, readonly TreeNode[]> = {};
  for (const s of required) if (!c.missing?.includes(s)) readings[s] = c.changes?.[s] ?? c.tree;
  for (const [s, tree] of Object.entries(c.changes ?? {})) if (!required.includes(s)) readings[s] = tree;
  return readings;
}

const BASE = SAME_TREE_SETTINGS[0];

const stateSet = (node: TreeNode) => [...new Set(node.states ?? [])].sort();
const sameList = (a: readonly unknown[], b: readonly unknown[]) => a.length === b.length && a.every((x, i) => x === b[i]);

function compareNodes(setting: string, base: readonly TreeNode[], here: readonly TreeNode[], path: number[], out: TreeDifference[]): void {
  for (let i = 0; i < Math.max(base.length, here.length); i++) {
    const at = [...path, i];
    const b = base[i];
    const h = here[i];
    if (!b || !h) {
      out.push({ setting, path: at, field: "node" });
      continue;
    }
    if (b.role !== h.role) out.push({ setting, path: at, field: "role" });
    if (b.name !== h.name) out.push({ setting, path: at, field: "name" });
    if (!sameList(stateSet(b), stateSet(h))) out.push({ setting, path: at, field: "states" });
    if (!sameList(b.actions ?? [], h.actions ?? [])) out.push({ setting, path: at, field: "actions" });
    if ((b.focus ?? null) !== (h.focus ?? null)) out.push({ setting, path: at, field: "focus" });
    compareNodes(setting, b.children ?? [], h.children ?? [], at, out);
  }
}

/** The settings a set of readings is compared under, in order: SAME_TREE_SETTINGS, then any others the kit read, sorted. */
function settingsOf(readings: TreeReadings): string[] {
  const required: readonly string[] = SAME_TREE_SETTINGS;
  return [...required, ...Object.keys(readings).filter((s) => !required.includes(s)).sort()];
}

/**
 * Every way a case's trees differ, setting by setting in the order of SAME_TREE_SETTINGS and then any other settings
 * the kit read, sorted. Each tree is compared with the base's, Pearl in light, node by node at the same place, depth
 * first; a node's fields are compared in TreeField's order before its children. A setting in SAME_TREE_SETTINGS with no
 * reading is a difference, and without the base's reading nothing else is compared.
 */
export function treeDifferences(readings: TreeReadings): TreeDifference[] {
  const out: TreeDifference[] = [];
  const base = readings[BASE];
  for (const setting of settingsOf(readings)) {
    const here = readings[setting];
    if (!here) out.push({ setting, path: [], field: "reading" });
    else if (base && setting !== BASE) compareNodes(setting, base, here, [], out);
  }
  return out;
}

function nodeAt(nodes: readonly TreeNode[] | undefined, path: readonly number[]): TreeNode | undefined {
  let node: TreeNode | undefined;
  for (const i of path) {
    node = nodes?.[i];
    nodes = node?.children;
  }
  return node;
}

const said = (node: TreeNode) => `${node.role} ${JSON.stringify(node.name)}`;
const listed = (items: readonly string[]) => `[${items.join(", ")}]`;

function sentence(d: TreeDifference, readings: TreeReadings): string {
  if (d.field === "reading") return `There is no reading under ${d.setting}. Fix: read the case's tree under every setting in SAME_TREE_SETTINGS.`;
  const b = nodeAt(readings[BASE], d.path);
  const h = nodeAt(readings[d.setting], d.path);
  const where = `at ${d.path.join(".")}`;
  const under = `Under ${d.setting}`;
  if (!b) return `${under}, there is an extra ${said(h!)} ${where}, which ${BASE} doesn't have.`;
  if (!h) return `${under}, the ${said(b)} ${where} is gone.`;
  const it = `${under}, the ${said(b)} ${where}`;
  if (d.field === "role") return `${it} has the role ${h.role}.`;
  if (d.field === "name") return `${it} is named ${JSON.stringify(h.name)}.`;
  if (d.field === "states") return `${it} reports ${listed(stateSet(h))}, where under ${BASE} it reports ${listed(stateSet(b))}.`;
  if (d.field === "actions") return `${it} offers ${listed(h.actions ?? [])}, where under ${BASE} it offers ${listed(b.actions ?? [])}.`;
  if (h.focus === undefined) return `${it} can't take focus, where under ${BASE} it is number ${b.focus} in the focus order.`;
  if (b.focus === undefined) return `${it} is number ${h.focus} in the focus order, where under ${BASE} it can't take focus.`;
  return `${it} is number ${h.focus} in the focus order, where under ${BASE} it is number ${b.focus}.`;
}

/**
 * What differs, as sentences a developer reads: one for each setting whose tree differs from the base's or is missing,
 * saying the first difference, how many more there are, and the fix. Empty when every reading is the same tree.
 */
export function sameTreeProblems(readings: TreeReadings): string[] {
  const differences = treeDifferences(readings);
  const problems: string[] = [];
  for (const setting of settingsOf(readings)) {
    const mine = differences.filter((d) => d.setting === setting);
    const first = mine[0];
    if (!first) continue;
    if (first.field === "reading") {
      problems.push(sentence(first, readings));
      continue;
    }
    const more = mine.length - 1;
    const also = more ? ` It differs in ${more} more ${more === 1 ? "place" : "places"} after that.` : "";
    problems.push(`${sentence(first, readings)}${also} Fix: find what reads the theme, the colour scheme or the contrast setting and changes this node, and make it change only how the node looks.`);
  }
  return problems;
}
