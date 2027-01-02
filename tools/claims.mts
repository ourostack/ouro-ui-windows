// Core's claims, run on Windows for every component the kit ships (KIT below). Each component spec in vendor/core/components
// names its claims; every one must have a Windows check here, so a claim core adds fails this until Windows proves it.
// The checks read UI Automation trees of the real window under the Windows settings each claim names (light, dark, a
// contrast theme, animations off, text size 225%), the controls' self-reports, and pixels sampled from screenshots.
// Usage: node tools/claims.mts <evidence dir>. Exit 1 when any claim fails or can't run.
import { panelProblems, type PanelCase } from "./panel-case.mts";
import { readFile, readdir, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { nameProblems } from "../vendor/core/ouro-accessible-name.mts";
import { SAME_TREE_SETTINGS, sameTreeProblems, type TreeNode } from "../vendor/core/ouro-same-tree.mts";
import { wordsAsReported } from "./pixels.mts";
import { sheetCaseProblems } from "./sheet-cases.mts";

const [dir] = process.argv.slice(2);
if (!dir) {
  process.stderr.write("usage: node tools/claims.mts <evidence dir>\n");
  process.exit(2);
}
const json = async (p: string) => {
  try {
    return JSON.parse((await readFile(p, "utf8")).replace(/^﻿/, ""));
  } catch {
    return null;
  }
};
const manifest = await json(new URL("../samples/OuroShop/Generated/mcpb.manifest.json", import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, "$1"));
/** The question the declaration asks before an action runs: the confirm text the MCP tool carries (core's actionText(action).confirm). */
const confirmOf = (id: string): string | undefined => {
  const find = (n: any): any => (n && typeof n === "object" ? (n.name === id && n._meta ? n : Object.values(n).map(find).find(Boolean)) : undefined);
  return find(manifest)?._meta?.["ouro.bot/confirm"];
};
const vendor = new URL("../vendor/core/", import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, "$1");
const claims = (await json(join(vendor, "components.claims.json")))?.claims as { id: string; tier: string; appliesTo: string[] }[];
/** The components this kit ships. Core specs more; each one joins here when its control does, with a check for each claim. */
const KIT = ["button", "badge", "card", "item", "checkbox", "text-field", "otp-field", "separator", "description-list", "tabs", "tab-bar", "sidebar", "item-group", "swipe-actions", "reorderable", "conversation-list", "dialog", "sheet", "confirm-dialog", "switch", "select", "field", "message", "reaction-bar", "message-list", "composer", "table", "page-header", "update-surface", "page", "two-pages", "centered"];
/** The panels that open over a page, and the bars of buttons: each holds buttons of its own (close, cancel, confirm, a reaction), which are its controls. */
const PANELS = ["dialog", "sheet", "confirm-dialog", "reaction-bar", "message-list", "composer"];
const specs = (await Promise.all((await readdir(join(vendor, "components"))).filter((f) => f.endsWith(".spec.json")).map((f) => json(join(vendor, "components", f))))).filter((s: any) => KIT.includes(s?.name));
const missing = KIT.filter((k) => !specs.some((s: any) => s.name === k));
if (missing.length) {
  process.stderr.write(`claims: no vendored spec for ${missing.join(", ")}. Fix: node scripts/provenance.mjs update <core tag>.\n`);
  process.exit(1);
}

/** Every dump, by the setting it was taken under. Each holds the list page and the gallery's two pages. */
const settings = ["light", "dark", "contrast", "noanim", "text225"] as const;
type Setting = (typeof settings)[number];
const dumps = Object.fromEntries(await Promise.all(settings.map(async (s) => [s, [await json(join(dir, `uia-${s}.json`)), await json(join(dir, `uia-gallery-${s}.json`)), await json(join(dir, `uia-fields-${s}.json`)), await json(join(dir, `uia-nav-${s}.json`)), await json(join(dir, `uia-lists-${s}.json`)), await json(join(dir, `uia-overlays-${s}.json`)), await json(join(dir, `uia-confirms-${s}.json`)), await json(join(dir, `uia-forms-${s}.json`)), await json(join(dir, `uia-chat-${s}.json`)), await json(join(dir, `uia-tables-${s}.json`)), await json(join(dir, `uia-screen-${s}.json`)), await json(join(dir, `uia-code-${s}.json`)), await json(join(dir, `uia-two-pages-${s}.json`)), await json(join(dir, `uia-centered-${s}.json`)), await json(join(dir, `uia-more-${s}.json`)), await json(join(dir, `uia-updates-${s}.json`)), ...await Promise.all([2, 3, 4, 5, 6].map((n) => json(join(dir, `uia-updates-${n}-${s}.json`))))].filter(Boolean)] as const))) as Record<Setting, any[]>;

await Promise.all(settings.map(async (s) => {
  const loading = await json(join(dir, `uia-loading-${s}.json`));
  if (loading) dumps[s].push(loading);
}));

const report = (e: any): Record<string, string> => {
  const m = /ouro:([\w-]+);(.*)$/.exec(String(e?.itemStatus ?? ""));
  return m ? { kind: m[1]!, ...Object.fromEntries(m[2]!.split(";").filter(Boolean).map((kv) => kv.split("=") as [string, string])) } : {};
};
/** The kit's controls of one kind under a setting (a composer's Send button is judged by the composer's checks, since it can be unavailable or busy and a button's spec has no case for that), each with its self-report and the rest of its page, keyed by automation id or name. */
/** A card on an app's own page with no heading in it: it has no title, and so no name and no words of its own to measure. */
const untitled = (e: any) => String(e.automationId).startsWith("screen.") && !e.name;
const of = (setting: Setting, kind: string) =>
  dumps[setting].flatMap((d) => (d.elements as any[]).map((e) => ({ e, r: report(e), dpi: (d.systemDpi ?? 96) / 96, page: d.elements as any[] })).filter((x) => x.r.kind === kind && !(kind === "card" && untitled(x.e)) && !(kind === "button" && x.e.automationId === "SendButton") && (scope === undefined || belongs(x, scope))));
/** What a component's own words and presses are drawn by: two pages have none but those of the pages they hold. */
const drawnBy = (setting: Setting, kind: string) =>
  kind === "two-pages" ? of(setting, "page").filter((x) => x.page.some((e) => report(e).kind === kind && inside(x.e.rect, e.rect))) : of(setting, kind);
const key = (x: { e: any }) => x.e.automationId || x.e.name;
/** While set, `of` returns only the elements of one spec case: the gallery id it carries, or an item inside it. */
let scope: string | undefined;
const belongs = (x: { e: any; r: Record<string, string> }, id: string) => key(x) === id || key(x).startsWith(`${id}.`) || x.r.list === id;

const lum = (hex: string) => {
  const c = [3, 5, 7].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255).map((v) => (v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
  return 0.2126 * c[0]! + 0.7152 * c[1]! + 0.0722 * c[2]!;
};
const ratio = (a: string, b: string) => {
  const [x, y] = [lum(a), lum(b)].sort((p, q) => q - p);
  return (x! + 0.05) / (y! + 0.05);
};
const near = (a: string, b: string) => [3, 5, 7].every((i) => Math.abs(parseInt(a.slice(i, i + 2), 16) - parseInt(b.slice(i, i + 2), 16)) <= 10);

type Result = { ok: boolean | null; detail: string };
const none = (what: string): Result => ({ ok: null, detail: `no ${what} in the evidence` });
const all = (xs: { ok: boolean; why: string }[], what: string): Result =>
  xs.length === 0 ? none(what) : { ok: xs.every((x) => x.ok), detail: `${xs.filter((x) => x.ok).length}/${xs.length} ${what}${xs.some((x) => !x.ok) ? `; failing: ${xs.filter((x) => !x.ok).map((x) => x.why).slice(0, 6).join("; ")}` : ""}` };

/** Whether one element's box lies within another's, give or take a pixel. */
const inside = (a: any, b: any) => Boolean(a && b) && a.x >= b.x - 1 && a.y >= b.y - 1 && a.x + a.width <= b.x + b.width + 1 && a.y + a.height <= b.y + b.height + 1;
/** The buttons of a panel: the controls inside its box, by name. */
const buttonsIn = (page: any[], panel: any) => page.filter((b) => b.controlType === "ControlType.Button" && inside(b.rect, panel.rect));
/** An update surface's buttons fit in the room its presentation gives them, and all of what it laid out is on screen: a button cut off shows less. */
const buttonsFit = (x: { e: any; r: Record<string, string>; dpi: number; page: any[] }) => {
  const bs = buttonsIn(x.page, x.e), names = (x.r.buttonNames ?? "").split("|").filter(Boolean);
  const span = (at: "x" | "y", size: "width" | "height") => bs.length ? (Math.max(...bs.map((b) => b.rect[at] + b.rect[size])) - Math.min(...bs.map((b) => b.rect[at]))) / x.dpi : 0;
  const wide = span("x", "width"), tall = span("y", "height"), laidWide = Number(x.r.buttonsWide), laidTall = Number(x.r.buttonsTall), room = Number(x.r.room);
  return { ok: bs.length === names.length && bs.every((b) => b.rect.height / x.dpi >= 44) && room > 0 && laidWide <= room + 1 && Math.abs(wide - laidWide) <= 2 && Math.abs(tall - laidTall) <= 2, why: `${key(x)}: ${bs.length} of ${names.length} buttons, laid out ${laidWide}x${laidTall} epx in ${room}, on screen ${wide.toFixed(0)}x${tall.toFixed(0)}` };
};
/** A banner with its button beside its words reads as one line: each text's middle is the button's. */
const bannerLevel = (x: { e: any; r: Record<string, string>; dpi: number; page: any[] }) => {
  const [button] = buttonsIn(x.page, x.e);
  if (x.r.badge !== "false" || x.r.stacked !== "false" || !button) return [];
  const middle = (b: any) => (b.rect.y + b.rect.height / 2) / x.dpi;
  const texts = x.page.filter((t) => t.controlType === "ControlType.Text" && inside(t.rect, x.e.rect) && !inside(t.rect, button.rect));
  return [{ ok: texts.length > 0 && texts.every((t) => Math.abs(middle(t) - middle(button)) <= 2), why: `${key(x)}: button's middle at ${middle(button).toFixed(0)}, ${texts.map((t) => `"${t.name}" at ${middle(t).toFixed(0)}`).join(", ")}` }];
};
const named = (page: any[], panel: any, name: string | undefined) => buttonsIn(page, panel).find((b) => b.name === name);
/** The panel's title is a level 2 heading and, when it has a description, its words are a text inside it. */
const headed = (page: any[], e: any) => e.name && page.some((h) => h.headingLevel === 2 && h.name === e.name && inside(h.rect, e.rect));
/** What UI Automation must see for each component (its spec's accessibility.windows). */
const spoken: Record<string, (x: { e: any; r: Record<string, string>; page: any[] }) => boolean> = {
  page: ({ e, r, page }) => {
    // Its title is a level 1 heading or, with hideTitle, only the pane's name.
    const titled = page.some((h) => h.controlType === "ControlType.Text" && h.headingLevel === 1 && h.name === e.name && inside(h.rect, e.rect));
    if (e.controlType !== "ControlType.Pane" || !e.name || titled === (r.hideTitle === "true")) return false;
    if (r.more === "true" && !named(page, e, r.moreLabel)?.isKeyboardFocusable) return false;
    const refresh = buttonsIn(page, e).find((button) => button.name === r.refreshLabel);
    return r.refreshable === "true"
      ? Boolean(refresh) && refresh!.isKeyboardFocusable && Number(r.refreshTarget) >= 44
      : refresh === undefined;
  },
  "two-pages": ({ e, r, page }) => {
    // No name of its own, and each page that shows is a pane named by its title, the main one first.
    const panes = page.filter((p) => report(p).kind === "page" && inside(p.rect, e.rect));
    return e.controlType === "ControlType.Group" && !e.name && !e.isKeyboardFocusable && panes.every((p) => p.controlType === "ControlType.Pane" && Boolean(p.name)) &&
      panes.length > 0 && panes[0].automationId === `screen.${r.main}` && panes.map((p) => p.automationId.replace(/^screen\./, "")).join(",") === r.reads;
  },
  "update-surface": ({ e, r, page }) => {
    if (e.controlType !== "ControlType.Group" || e.name !== "Update status") return false;
    const names = (r.buttonNames ?? "").split("|").filter(Boolean);
    const buttons = buttonsIn(page, e);
    const bars = page.filter((x) => x.controlType === "ControlType.ProgressBar" && inside(x.rect, e.rect));
    const knownBar = r.barName
      ? bars.length === 1 && bars[0]!.name === r.barName
      : bars.length === 0;
    return knownBar && buttons.length === names.length && names.every((name) => buttons.some((button) => button.name === name));
  },
  sidebar: ({ e, r, page }) => e.controlType === "ControlType.ListItem" && e.name === r.spokenName && tabList(page, r)?.controlType === "ControlType.List" && Boolean(tabList(page, r)?.name),
  "tab-bar": ({ e, r, page }) => e.controlType === "ControlType.ListItem" && Boolean(e.name) && tabList(page, r)?.controlType === "ControlType.List" && Boolean(tabList(page, r)?.name),
  tabs: ({ e, r, page }) => e.controlType === "ControlType.TabItem" && Boolean(e.name) && tabList(page, r)?.controlType === "ControlType.Tab" && Boolean(tabList(page, r)?.name),
  button: ({ e }) => e.controlType === "ControlType.Button" && Boolean(e.name) && e.isKeyboardFocusable,
  badge: ({ e }) => e.controlType === "ControlType.Text" && Boolean(e.name) && !e.isKeyboardFocusable,
  card: ({ e }) => e.controlType === "ControlType.Group" && Boolean(e.name),
  "page-header": ({ e, r, page }) =>
    e.controlType === "ControlType.Group" && !e.name && !e.isKeyboardFocusable && Boolean(e.rect) &&
    page.some((h) => h.controlType === "ControlType.Text" && h.headingLevel === Number(r.level) && Boolean(h.name) && inside(h.rect, e.rect)) && buttonsIn(page, e).length === Number(r.actions),
  item: ({ e, r }) => (r.pressable === "true" ? e.controlType === "ControlType.Button" && e.isKeyboardFocusable && Boolean(e.helpText) : e.controlType === "ControlType.Group" && !e.isKeyboardFocusable) && Boolean(e.name),
  checkbox: ({ e, r }) =>
    e.controlType === "ControlType.CheckBox" && e.isKeyboardFocusable && Boolean(e.name) && e.toggleState === { on: "On", off: "Off", mixed: "Indeterminate" }[r.state!] && (r.required !== "true" || e.name.endsWith(", required")),
  switch: ({ e, r }) =>
    e.controlType === "ControlType.Button" && e.isKeyboardFocusable && Boolean(e.name) && e.toggleState === { on: "On", off: "Off" }[r.state!] && (r.described === "true") === Boolean(e.helpText) && (r.required !== "true" || e.name.endsWith(", required")),
  field: ({ e, r }) => e.controlType === "ControlType.Edit" && e.isKeyboardFocusable && Boolean(e.name) && (r.described === "true") === Boolean(e.helpText) && (r.required !== "true" || e.name.endsWith(", required")),
  select: ({ e, r }) =>
    e.controlType === "ControlType.ComboBox" && e.isKeyboardFocusable && Boolean(e.name) && (r.described === "true") === Boolean(e.helpText) && (r.required !== "true" || e.name.endsWith(", required")),
  "text-field": ({ e, r }) => e.controlType === "ControlType.Edit" && e.isKeyboardFocusable && Boolean(e.name) && (r.described === "true") === Boolean(e.helpText) && (r.required !== "true" || e.name.endsWith(", required")),
  "otp-field": ({ e, r }) => e.controlType === "ControlType.Edit" && e.isKeyboardFocusable === (r.disabled !== "true") && Boolean(e.name) && typeof e.value === "string" && (r.described === "true") === Boolean(e.helpText) && (r.required !== "true" || e.name.endsWith(", required")),
  separator: ({ e, r }) => (r.labelled === "true" ? e.controlType === "ControlType.Text" && Boolean(e.name) : e.controlType === "ControlType.Separator") && !e.isKeyboardFocusable,
  dialog: ({ e, r, page }) => e.controlType === "ControlType.Window" && Boolean(e.name) && (r.hideTitle === "true" || Boolean(headed(page, e))) && Boolean(named(page, e, r.close)),
  sheet: ({ e, r, page }) => e.controlType === "ControlType.Pane" && Boolean(e.name) && (r.hideTitle === "true" || Boolean(headed(page, e))) && Boolean(named(page, e, r.close)),
  "confirm-dialog": ({ e, r, page }) =>
    e.controlType === "ControlType.Window" && Boolean(e.name) && Boolean(headed(page, e)) && Boolean(named(page, e, r.cancel)) && Boolean(named(page, e, r.confirm)) &&
    (r.action === "none" || (confirmOf(r.action!) !== undefined && page.some((t) => t.controlType === "ControlType.Text" && t.name === confirmOf(r.action!) && inside(t.rect, e.rect)))),
  "item-group": ({ e, r, page }) =>
    r.loading === "true"
      ? e.controlType === "ControlType.Group" && Boolean(e.name) && !e.isKeyboardFocusable &&
        page.filter((x) => x.controlType === "ControlType.Text" && x.name === r.loadingLabel && inside(x.rect, e.rect)).length === 1
      : r.showsEmpty === "true"
      ? e.controlType === "ControlType.Text" && Boolean(e.name) && !e.isKeyboardFocusable
      : e.controlType === "ControlType.List" && Boolean(e.name) && !e.isKeyboardFocusable && Boolean(e.rect) &&
        page.filter((x) => x.controlType === "ControlType.ListItem" && inside(x.rect, e.rect)).length === Number(r.items),
  table: ({ e, r, page }) => {
    if (e.controlType !== "ControlType.Table" || !e.name || e.isKeyboardFocusable || !e.rect) return false;
    const within = (type: string) => page.filter((x) => x.controlType === type && inside(x.rect, e.rect));
    if (r.showsEmpty === "true") return within("ControlType.Text").some((t) => t.name === r.emptyText) && within("ControlType.HeaderItem").length === 0;
    const heads = within("ControlType.HeaderItem");
    const rowsSpoken = r.linked === "true" ? within("ControlType.Button").filter((b) => !heads.includes(b)).length : within("ControlType.DataItem").length;
    return within("ControlType.Header").length === 1 && heads.length === Number(r.columns) && rowsSpoken === Number(r.rows) && (r.sorted !== "true" || heads.some((h) => h.name === r.sortedName));
  },
  "swipe-actions": ({ e, r, page }) =>
    e.controlType === "ControlType.Group" && Boolean(e.name) && !e.isKeyboardFocusable && Boolean(e.rect) &&
    page.some((x) => x.controlType === "ControlType.Button" && x.name === r.button && inside(x.rect, e.rect)),
  reorderable: ({ e, r, page }) => {
    const labels = (r.rowLabels ?? "").split("|").filter(Boolean), names = (r.handleNames ?? "").split("|").filter(Boolean);
    return e.controlType === "ControlType.Group" && Boolean(e.name) && !e.isKeyboardFocusable && Boolean(e.rect) && labels.length === Number(r.rows) && names.length === labels.length &&
      labels.every((l) => page.some((x) => x.controlType === "ControlType.Text" && x.name === l && inside(x.rect, e.rect))) &&
      names.every((n) => page.some((x) => x.controlType === "ControlType.Button" && x.name === n && inside(x.rect, e.rect)));
  },
  "conversation-list": ({ e, r, page }) => {
    if (r.showsEmpty === "true") return e.controlType === "ControlType.Text" && Boolean(e.name) && !e.isKeyboardFocusable;
    const names = (r.rowNames ?? "").split("|").filter(Boolean), mores = (r.moreNames ?? "").split("|").filter(Boolean);
    return e.controlType === "ControlType.Group" && Boolean(e.name) && !e.isKeyboardFocusable && Boolean(e.rect) && names.length === Number(r.rows) && mores.length === names.length &&
      names.every((n) => page.some((x) => x.controlType === "ControlType.ListItem" && x.name === n && inside(x.rect, e.rect))) &&
      mores.every((n) => page.some((x) => x.controlType === "ControlType.Button" && x.name === n && inside(x.rect, e.rect)));
  },
  "reaction-bar": ({ e, r, page }) => {
    const names = (r.buttonNames ?? "").split("|").filter(Boolean), buttons = buttonsIn(page, e);
    return e.controlType === "ControlType.Group" && Boolean(e.name) && !e.isKeyboardFocusable && Boolean(e.rect) && names.length === Number(r.pills) && buttons.length === names.length &&
      names.every((n) => buttons.some((b) => b.name === n));
  },
  "message-list": ({ e, r, page }) => {
    const items = page.filter((x) => x.controlType === "ControlType.ListItem" && inside(x.rect, e.rect));
    const realized = Number(r.realized);
    // The rows sit in a ListView of their own, which has to stay a Pane, or a screen reader hears a list in a list.
    const lists = page.filter((x) => x.controlType === "ControlType.List" && inside(x.rect, e.rect));
    return e.controlType === "ControlType.List" && Boolean(e.name) && !e.isKeyboardFocusable && Boolean(e.rect) && lists.length === 1 &&
      (Number(r.messages) < 100 ? items.length === Number(r.messages) && realized <= items.length : items.length > 0 && realized < 100) &&
      (r.hasOlder === "true" ? Boolean(named(page, e, r.olderName)) : true);
  },
  composer: ({ e, r, page }) => {
    const edit = page.find((x) => x.controlType === "ControlType.Edit" && x.name === r.spokenName && inside(x.rect, e.rect));
    return e.controlType === "ControlType.Group" && Boolean(e.name) && e.name === r.spokenName && !e.isKeyboardFocusable && Boolean(e.rect) &&
      Boolean(edit) && edit.isKeyboardFocusable && Boolean(named(page, e, r.sendName)) &&
      (r.reasoned === "true"
        ? edit.helpText === r.reason && page.some((x) => x.controlType === "ControlType.Text" && x.name === r.reason && inside(x.rect, e.rect))
        : !edit.helpText);
  },
  message: ({ e, r }) => e.controlType === "ControlType.ListItem" && !e.isKeyboardFocusable && Boolean(e.name) && e.name === r.spokenName,
  "description-list": ({ e, r, page }) =>
    e.controlType === "ControlType.List" && Number(r.items) > 0 && Boolean(e.rect) &&
    page.filter((x) => x.controlType === "ControlType.ListItem" && /., ./.test(x.name ?? "") && inside(x.rect, e.rect)).length === Number(r.items),
};
/** The tab list of a tab item, found on its page by the id the item reports. */
const tabList = (page: any[], r: Record<string, string>) => page.find((x) => x.automationId === r.list);
/** The colour pairs each component draws, from its self-report: words at 4.5:1, and edges and marks a person must see at 3:1. */
const pairs = (r: Record<string, string>): [string, string, string, number][] => {
  switch (r.kind) {
    case "page":
      return [["title", r.title ?? "", r.surface ?? "", 4.5], ["refresh icon", r.button ?? "", r.buttonBehind ?? "", 4.5],
        ...(r.more === "true" ? [["spinner", r.moreSpinner ?? "", r.moreBehind ?? "", 3] as [string, string, string, number]] : []),
        ["mark", r.mark ?? "", r.markInner ?? "", 3]];
    case "update-surface":
      return [
        ["title", r.title ?? "", r.surface ?? "", 4.5],
        ["quiet", r.quiet ?? "", r.surface ?? "", 4.5],
        ...(r.descriptionShown === "true" ? [["description", r.description ?? "", r.surface ?? "", 4.5] as [string, string, string, number]] : []),
        ...(r.badge === "true" ? [["badge", r.badgeText ?? "", r.badgeFill ?? "", 4.5] as [string, string, string, number]] : []),
        ...(r.dot === "true" ? [["dot", r.dotColor ?? "", r.dotBehind ?? "", 3] as [string, string, string, number]] : []),
        ...(r.edgeShown === "true" ? [["edge", r.edge ?? "", r.surface ?? "", 3] as [string, string, string, number]] : []),
        ...(r.barShown === "true" ? [["bar", r.bar ?? "", r.barBehind ?? "", 3] as [string, string, string, number]] : []),
      ];
    case "button":
    case "badge":
      return [["label", r.label!, r.behind!, 4.5]];
    case "text-field":
    case "otp-field":
      return [["label", r.label!, r.behind!, 4.5], ["text", r.text!, r.field!, 4.5], ["description", r.description!, r.behind!, 4.5], ["placeholder", r.placeholder!, r.field!, 4.5], ["error", r.error!, r.behind!, 4.5], ["edge", r.edge!, r.behind!, 3]];
    case "checkbox":
      return [["label", r.label!, r.behind!, 4.5], ["description", r.description!, r.behind!, 4.5], ["edge", r.edge!, r.behind!, 3], ...(r.state === "off" ? [] : [["tick", r.tick!, r.checked!, 3] as [string, string, string, number]])];
    case "field":
      return [["label", r.label!, r.behind!, 4.5], ["description", r.description!, r.behind!, 4.5], ["error", r.error!, r.behind!, 4.5]];
    case "select":
      return [["label", r.label!, r.behind!, 4.5], ["text", r.text!, r.field!, 4.5], ["description", r.description!, r.behind!, 4.5], ["placeholder", r.placeholder!, r.field!, 4.5], ["error", r.error!, r.behind!, 4.5], ["edge", r.edge!, r.behind!, 3], ["pressed", r.pressedText!, r.pressedFill!, 3]];
    case "switch":
      return [["label", r.label!, r.behind!, 4.5], ["description", r.description!, r.behind!, 4.5], ["edge", r.edge!, r.behind!, 3], ["thumb", r.thumb!, r.track!, 3]];
    case "page-header":
      return [["title", r.title!, r.behind!, 4.5], ["eyebrow", r.eyebrow!, r.behind!, 4.5], ["description", r.description!, r.behind!, 4.5]];
    case "separator":
      return r.labelled === "true" ? [["label", r.label!, r.behind!, 4.5]] : [];
    case "tab-bar":
      return [["label", r.label!, r.behind!, 4.5]];
    case "sidebar":
      return [["label", r.label!, r.behind!, 4.5], ["section heading", r.section!, r.plain!, 4.5], ...(r.badge === "true" ? [["badge", r.badgeText!, r.badgeFill!, 4.5] as [string, string, string, number]] : [])];
    case "tabs":
      return [["label", r.label!, r.behind!, 4.5], ...(r.selected === "true" ? [["line", r.line!, r.behind!, 3] as [string, string, string, number]] : [])];
    case "item-group":
      return [r.showsEmpty === "true" ? ["empty message", r.empty!, r.behind!, 4.5] : ["label", r.label!, r.behind!, 4.5]];
    case "table":
      return r.showsEmpty === "true" ? [["empty message", r.empty!, r.behind!, 4.5]] : [["header", r.header!, r.behind!, 4.5], ["words", r.label!, r.behind!, 4.5]];
    case "swipe-actions":
      return [["action", r.action!, r.actionFill!, 4.5], ["menu icon", r.menu!, r.behind!, 3]];
    case "reorderable":
      return [["row words", r.words!, r.behind!, 4.5], ["handle", r.handle!, r.behind!, 3]];
    case "conversation-list":
      return r.showsEmpty === "true" ? [["empty message", r.muted!, r.behind!, 4.5]] : [["title", r.title!, r.behind!, 4.5], ["time and preview", r.muted!, r.behind!, 4.5], ...(Number(r.unread) > 0 ? [["unread dot", r.dot!, r.behind!, 3] as [string, string, string, number]] : [])];
    case "message":
      return [["words", r.label!, r.bubble!, 4.5], ["author and time", r.muted!, r.behind!, 4.5], ...(r.failed === "true" ? [["not sent", r.error!, r.behind!, 4.5] as [string, string, string, number]] : [])];
    case "message-list":
      return [["words", r.words!, r.behind!, 4.5]];
    case "composer":
      return [["words", r.text!, r.field!, 4.5], ["placeholder", r.placeholder!, r.field!, 4.5], ["reason", r.muted!, r.behind!, 4.5], ["edge", r.edge!, r.behind!, 3], ["send words", r.sendText!, r.send!, 4.5]];
    case "reaction-bar":
      return [["pill words", r.words!, r.pill!, 4.5], ["own pill words", r.ownWords!, r.ownFill!, 4.5]];
    case "description-list":
      return [["term", r.term!, r.behind!, 4.5], ["details", r.details!, r.behind!, 4.5]];
    default:
      return [["title", r.title!, r.surface!, 4.5], ["description", r.description!, r.surface!, 4.5]];
  }
};
/** The components whose pressed state is a fill, so they never scale. */
const NO_SCALE = ["select"];
/** The components whose side-by-side parts stack at large text sizes. */
const STACKS = ["card", "page-header", "item", "description-list", "dialog", "sheet", "confirm-dialog", "update-surface"];

// The cases page (samples/OuroShop/OuroShop.WinUI/SpecCases.cs), as tools/walk read it at the real window: each case's UI Automation tree and the
// stops Tab and Shift+Tab made, in every theme and mode; and what the keys of tools/walk/keys.json did.
interface Node { id: string; automationId: string; role: string; name: string; states: string[]; actions: string[]; focusable: boolean; children: Node[] }
interface Stop { id: string; role: string; name: string; case: string | null; slot: string | null }
interface Panel { tree: Node; bounds?: { sheet: { x: number; y: number; width: number; height: number }; host: { x: number; y: number; width: number; height: number } } | null; focusOnOpening: Stop; forward: Stop[]; back: Stop[] }
interface Reading { trees: Record<string, Node>; forward: Stop[]; back: Stop[]; panels: Record<string, Panel>; faults: Record<string, string> }
const readings = Object.fromEntries(await Promise.all(SAME_TREE_SETTINGS.map(async (s) => [s, await json(join(dir, `tree-${s}.json`))]))) as Record<string, Reading | null>;
const BASE = SAME_TREE_SETTINGS[0];

interface Scenario { component: string; says: string[]; cases?: Record<string, unknown>; events?: string[]; closes?: string[]; do?: string[]; walk?: boolean; tree?: boolean; unobserved?: string }
const plan = (await json(new URL("./walk/keys.json", import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, "$1")))?.scenarios as Scenario[];
const pressed = (await json(join(dir, "keys.json"))) as { component: string; on: string; says: string[]; ok: boolean; steps: { step: string; got: string }[] }[] | null;

const same = (a: Stop, b: Stop) => a.id === b.id;
/** One case under one setting: its tree, and the stops Tab makes in it, from the one focus starts on, and Shift+Tab, turned to start there too. */
const reading = (setting: string, component: string, id: string): { tree: Node; stops: Stop[]; back: Stop[] } | undefined => {
  const all = readings[setting];
  const at = `case.${component}.${id}`;
  const panel = all?.panels[`${component}.${id}`];
  if (panel) {
    // A panel keeps focus inside, so its order is a ring: read it from the control that takes focus when it opens, or, when the panel itself does, from the first.
    const forward = panel.forward.filter((s) => s.case === at || !s.id);
    const from = forward.findIndex((s) => same(s, panel.focusOnOpening));
    const stops = from > 0 ? [...forward.slice(from), ...forward.slice(0, from)] : forward;
    const round = panel.back.filter((s) => s.case === at || !s.id).reverse();
    const turn = round.findIndex((s) => stops[0] && same(s, stops[0]));
    return { tree: panel.tree, stops, back: turn > 0 ? [...round.slice(turn), ...round.slice(0, turn)] : round };
  }
  const tree = all?.trees[at];
  return all && tree ? { tree, stops: all.forward.filter((s) => s.case === at), back: all.back.filter((s) => s.case === at).reverse() } : undefined;
};
/** Why a case has no reading: what tools/walk met when it tried. */
const unread = (setting: string, component: string, id: string) => {
  const fault = readings[setting]?.faults[`${component}.${id}`];
  return `${id} wasn't read${fault ? `: ${fault}` : readings[setting] ? "" : `, and nothing was under ${setting}`}`;
};
/** What cut the walk over the page short, for the cases it never reached. */
const cut = (settings: readonly string[]) => settings.flatMap((s) => ["Tab", "Shift+Tab"].flatMap((way) => (readings[s]?.faults[way] ? [`; under ${s}, ${way} ended early: ${readings[s]!.faults[way]}`] : []))).join("");
const under = (node: Node): Node[] => [node, ...node.children.flatMap(under)];
/** What a role in a spec is to UI Automation here: a tab, a navigation row and a sortable header are pressed like buttons, and a switch is a Button that toggles. */
const ROLES: Record<string, string[]> = { button: ["Button", "TabItem", "ListItem", "HeaderItem", "ComboBox"], checkbox: ["CheckBox", "Button"], textbox: ["Edit"], listitem: ["ListItem"] };
const said = (s: Stop) => (s.slot ? `[${s.slot}]` : `${s.role} "${s.name}"`);
/** The cases of a component a check reads: the one in scope while a case is judged, or all of them. */
const casesOf = (kind: string) => (specs.find((s: any) => s.name === kind).cases as any[]).filter((c) => scope === undefined || scope === `gallery.${kind}.${c.id}`);
const ran = (kind: string) => (pressed ?? []).filter((r) => r.component === kind && (scope === undefined || scope === `gallery.${kind}.${r.on}`));
const failedAt = (r: { on: string; steps: { step: string; got: string }[] }) => `${r.on} at "${r.steps.at(-1)?.step}": ${r.steps.at(-1)?.got || "nothing"}`;
/** The ways each component's panel, list or menu closes, each of which has to give focus back. */
const CLOSES: Record<string, string[]> = {
  dialog: ["Escape", "button", "outside", "replaced"],
  sheet: ["Escape", "button", "outside", "left", "replaced"],
  "confirm-dialog": ["Escape", "button", "choice", "replaced"],
  select: ["Escape", "choice", "outside"],
  "swipe-actions": ["Escape", "choice", "outside", "replaced"],
  reorderable: ["Escape", "choice", "outside"],
  "conversation-list": ["Escape", "choice", "outside", "replaced"],
};
/** A scenario's own record. Several scenarios can share a case and its words, and the walk records them in the plan's order, so the second one's record is the second. */
const recordOf = (s: Scenario, on: string) => {
  const alike = (x: { component: string; says: string[] }) => x.component === s.component && JSON.stringify(x.says) === JSON.stringify(s.says);
  const nth = plan.filter((p) => p.do && alike(p) && on in p.cases!).indexOf(s);
  const r = (pressed ?? []).filter((r) => r.on === on && alike(r))[nth];
  return r && r.steps.length > 0 ? r : undefined;
};
/** The scenarios of the plan that have run for a component, each with its record; a planned case with no record failed to run. */
const done = (kind: string, of: (s: Scenario) => boolean) =>
  plan.filter((s) => s.component === kind && s.do && of(s)).flatMap((s) => Object.keys(s.cases!).filter((on) => scope === undefined || scope === `gallery.${kind}.${on}`).map((on) => ({ s, on, r: recordOf(s, on) })));
/** The elements a person or an agent uses or looks at, which need a name. */
const NAMED = ["Button", "CheckBox", "ComboBox", "Edit", "HeaderItem", "Hyperlink", "Image", "ListItem", "MenuItem", "TabItem"];
/** The words a component shows on its own control, from its case's props. */
const WORDS: Record<string, (p: any) => string | undefined> = {
  button: (p) => p.label, badge: (p) => p.text, card: (p) => p.title, "page-header": (p) => p.title, page: (p) => (p.hideTitle ? undefined : p.title), item: (p) => p.title, checkbox: (p) => p.label, switch: (p) => p.label, "text-field": (p) => p.label, "otp-field": (p) => p.label, select: (p) => p.label, separator: (p) => p.label,
  field: (p) => p.label, dialog: (p) => (p.hideTitle ? undefined : p.title), sheet: (p) => p.title, "confirm-dialog": (p) => p.title,
};
const asTree = (node: Node, stops: Stop[]): TreeNode => {
  const at = stops.findIndex((s) => s.id === node.id);
  return { role: node.role, name: node.name, states: [...node.states, ...(node.focusable ? ["focusable"] : [])], actions: node.actions, ...(at >= 0 ? { focus: at + 1 } : {}), children: node.children.map((n) => asTree(n, stops)) };
};

/** A group that is no stop of its own: a screen reader finds what each case holds, in order, and nothing for the group. */
const heldInOrder = (kind: string) => all(casesOf(kind).map((c) => {
  const r = reading(BASE, kind, c.id);
  if (!r) return { ok: false, why: unread(BASE, kind, c.id) };
  const flat = (n: Node): Node[] => [n, ...(n.role === "Button" ? [] : n.children.flatMap(flat))];
  const nodes = flat(r.tree);
  const heard = nodes.filter((n) => ["Image", "Text", "Button"].includes(n.role)).map((n) => `${n.states.some((s) => s.startsWith("heading")) ? "heading" : n.role.toLowerCase()} "${n.name}"`);
  const want = (c.agent.children as { role: string; name: string }[]).map((n) => `${n.role} "${n.name}"`);
  return { ok: heard.join() === want.join() && !nodes.some((n) => n.automationId === "screen.intro"), why: `${c.id}: reads ${heard.join(", ") || "nothing"}` };
}), `${kind} cases read in order, with no stop for the group`);

const checks: Record<string, (kind: string) => Result> = {
  "focus.order": (kind) => all(casesOf(kind).map((c) => {
    const r = reading(BASE, kind, c.id);
    if (!r) return { ok: false, why: unread(BASE, kind, c.id) };
    const want = c.focusOrder as { role?: string; name?: string; slot?: string }[];
    const ordered = r.stops.length === want.length && want.every((w, i) => (w.slot ? r.stops[i]!.slot === w.slot : !r.stops[i]!.slot && r.stops[i]!.name === w.name && ROLES[w.role!]!.includes(r.stops[i]!.role)));
    const back = r.back.length === r.stops.length && r.back.every((s, i) => same(s, r.stops[i]!));
    const places = r.stops.map((s) => under(r.tree).findIndex((n) => n.id === s.id));
    // The order a screen reader reads: a panel's first stop is where focus starts, and the rest follow it.
    const read = places.every((p, i) => p >= 0 && (i === 0 || p > places[i - 1]!));
    return { ok: ordered && back && read, why: `${c.id}: Tab stops at ${r.stops.map(said).join(", ") || "nothing"}${back ? "" : `; Shift+Tab, read forwards, at ${r.back.map(said).join(", ") || "nothing"}`}${read ? "" : "; not in the order a screen reader reads"}${cut([BASE])}` };
  }), `${kind} cases whose stops, by Tab and back by Shift+Tab, are the spec's focusOrder`),
  "focus.returns": (kind) => {
    const runs = done(kind, (s) => Boolean(s.closes));
    const missing = scope === undefined ? CLOSES[kind]!.filter((w) => !runs.some((x) => x.s.closes!.includes(w))) : [];
    return all([...runs.map(({ s, on, r }) => ({ ok: r?.ok === true, why: r ? failedAt(r) : `${on}, closed by ${s.closes!.join(", ")}, wasn't run` })), ...missing.map((w) => ({ ok: false, why: `nothing closes it by ${w}` }))],
      `${kind} runs that opened it and closed it (${CLOSES[kind]!.join(", ")}) with focus back where it belongs`);
  },
  "keyboard.operable": (kind) => {
    const spec = specs.find((s: any) => s.name === kind);
    const mine = plan.filter((s) => s.component === kind);
    const runs = done(kind, () => true);
    const unseen = mine.filter((s) => s.unobserved);
    const problems: string[] = [];
    if (scope === undefined) {
      // Every word of the spec's keyboard line is shown by a scenario, by the walk or by the tree, or says why it isn't.
      const left = mine.flatMap((s) => s.says).reduce((text, q) => text.replaceAll(q, " "), String(spec.accessibility.keyboard));
      if (/[\p{L}\p{N}]/u.test(left)) problems.push(`nothing shows "${left.trim()}"`);
      for (const q of mine.flatMap((s) => s.says)) if (!spec.accessibility.keyboard.includes(q)) problems.push(`the spec no longer says "${q}"`);
      for (const e of spec.events as { name: string }[]) if (!mine.some((s) => s.events?.includes(e.name))) problems.push(`no key raises ${e.name}`);
      for (const c of spec.cases as any[]) if (c.focusOrder.length > 0 && !runs.some((x) => x.on === c.id)) problems.push(`no key is pressed on ${c.id}`);
      if (mine.some((s) => s.walk)) { const w = checks["focus.order"]!(kind); if (w.ok !== true) problems.push(`the Tab walk: ${w.detail}`); }
      if (mine.some((s) => s.tree)) for (const c of spec.cases as any[]) {
        const want = (c.agent.children ?? []).filter((n: any) => n.role === "listitem").map((n: any) => n.name);
        const tree = reading(BASE, kind, c.id)?.tree;
        const got = tree ? under(tree).filter((n) => n.role === "ListItem").map((n) => n.name) : [];
        if (JSON.stringify(got) !== JSON.stringify(want)) problems.push(`${c.id} reads ${got.join("; ") || "nothing"}, not ${want.join("; ")}`);
      }
    }
    const r = all([...runs.map(({ on, r }) => ({ ok: r?.ok === true, why: r ? failedAt(r) : `${on} wasn't run` })), ...problems.map((why) => ({ ok: false, why }))], `${kind} runs of the spec's keys at the real window`);
    return scope === undefined && unseen.length ? { ...r, detail: `${r.detail}. Not observed: ${unseen.map((s) => `${s.says.length ? `"${s.says.join('", "')}"` : s.events!.join(", ")} (${s.unobserved})`).join("; ")}` } : r;
  },
  "name.well-formed": (kind) => all(casesOf(kind).flatMap((c) => {
    const r = reading(BASE, kind, c.id);
    if (!r) return [{ ok: false, why: unread(BASE, kind, c.id) }];
    const nodes = under(r.tree).filter((n) => n.automationId !== `case.${kind}.${c.id}` || n.name);
    const words = WORDS[kind]?.(c.props);
    const shows = words === undefined ? [] : [{ ok: nodes.some((n) => n.name && nameProblems(n.name, words).length === 0), why: `${c.id}: nothing is named with the words it shows, "${words}"` }];
    return [...shows, ...nodes.filter((n) => n.name || NAMED.includes(n.role)).map((n) => { const p = nameProblems(n.name); return { ok: p.length === 0, why: `${c.id}: ${n.role} "${n.name}" ${p.join(", ")}` }; })];
  }), `names in ${kind} cases that a screen reader can say, with the words the control shows`),
  "theme.same-tree": (kind) => all(casesOf(kind).map((c) => {
    const trees = Object.fromEntries(SAME_TREE_SETTINGS.flatMap((s) => { const r = reading(s, kind, c.id); return r ? [[s, [asTree(r.tree, r.stops)]]] : []; }));
    const problems = sameTreeProblems(trees);
    return { ok: problems.length === 0, why: `${c.id}: ${problems.slice(0, 2).join(" ")}${cut(SAME_TREE_SETTINGS)}` };
  }), `${kind} cases with one tree under all ${SAME_TREE_SETTINGS.length} themes and modes`),

  "name.spoken": (kind) => kind === "centered" ? heldInOrder(kind) : all(of("light", kind).map((x) => ({ ok: spoken[kind]!(x), why: `${key(x)}: ${x.e.controlType} "${x.e.name}" focusable ${x.e.isKeyboardFocusable} help "${x.e.helpText ?? ""}"` })), `${kind}s named and typed as the spec says`),
  "dismiss.reachable": (kind) => all(of("light", kind).map((x) => { const b = named(x.page, x.e, x.r.close); return { ok: Boolean(b) && b.isKeyboardFocusable, why: `${key(x)}: close "${x.r.close}" ${b ? `found, focusable ${b.isKeyboardFocusable}` : "not found inside it"}` }; }), `${kind}s with a named Close button a screen reader reaches`),
  "target.touch": (kind) => kind === "update-surface"
    ? all((["light", "text225"] as const).flatMap((s) => of(s, kind).map(buttonsFit)).concat(of("light", kind).flatMap(bannerLevel), of("light", kind).flatMap((x) => {
      const bs = buttonsIn(x.page, x.e);
      return bs.length === 0 ? [{ ok: true, why: `${key(x)} has no buttons` }] : bs.map((b) => ({ ok: b.rect.width / x.dpi >= 44 && b.rect.height / x.dpi >= 44, why: `${key(x)} "${b.name}" ${(b.rect.width / x.dpi).toFixed(0)}x${(b.rect.height / x.dpi).toFixed(0)} epx` }));
    })), `${kind} button checks: at least 44x44 epx, whole, and level with a banner's words`)
    : PANELS.includes(kind)
      ? all(of("light", kind).flatMap((x) => { const bs = buttonsIn(x.page, x.e); return bs.length === 0 ? [{ ok: kind === "message-list", why: `${key(x)} has no buttons` }] : bs.map((b) => ({ ok: b.rect.width / x.dpi >= 44 && b.rect.height / x.dpi >= 44, why: `${key(x)} "${b.name}" ${(b.rect.width / x.dpi).toFixed(0)}x${(b.rect.height / x.dpi).toFixed(0)} epx` })); }), `${kind} buttons at least 44x44 epx`)
      : all(of("light", kind).map((x) => !x.e.rect ? { ok: false, why: `${key(x)} not on screen` } : ({ ok: x.e.rect.width / x.dpi >= 44 && x.e.rect.height / x.dpi >= 44, why: `${key(x)} ${(x.e.rect.width / x.dpi).toFixed(0)}x${(x.e.rect.height / x.dpi).toFixed(0)} epx` })), `${kind}s at least 44x44 epx`),
  "motion.reduced": (kind) => {
    const on = drawnBy("light", kind), off = drawnBy("noanim", kind);
    if (!on.length || !off.length) return none(`${kind}s with animations on and off`);
    if (kind === "item-group") return all([
      ...on.map((x) => ({ ok: x.r.loading === "true" ? x.r.animating === "true" && Number(x.r.loadingFrames) > 0 && Number(x.r.loadingEarly) === 1 && Number(x.r.loadingMin) < 1 : x.r.animating === "false", why: `${key(x)} on: ${x.r.loadingFrames} frames, early ${x.r.loadingEarly}, minimum ${x.r.loadingMin}` })),
      ...off.map((x) => ({ ok: x.r.animating === "false" && Number(x.r.loadingMin) === 1, why: `${key(x)} off: animating ${x.r.animating}, minimum ${x.r.loadingMin}` })),
    ], "item groups: loading outlines stay still for a second, then breathe, and stay still with animations off");
    // A select's pressed state is a fill and never a scale, so its scale is 1 with animations on too.
    const scales = !NO_SCALE.includes(kind);
    return all([...on.map((x) => ({ ok: scales ? Number(x.r.pressScale) < 1 : Number(x.r.pressScale) === 1, why: `${key(x)} on: ${x.r.pressScale}` })), ...off.map((x) => ({ ok: Number(x.r.pressScale) === 1, why: `${key(x)} off: ${x.r.pressScale}` }))], `${kind}s: press scale 0.97 with animations on, 1 with them off`);
  },
  "text.reflows": (kind) => {
    const small = new Map(drawnBy("light", kind).map((x) => [key(x), x]));
    // A panel whose title is hidden has no title text to measure (its words are the content's).
    // Nor has a button that shows a symbol in place of its words.
    const big = drawnBy("text225", kind).filter((x) => small.has(key(x)) && x.r.symbol !== "true" && x.r.accessory !== "true" && x.r.collapsed !== "true" && x.r.hideTitle !== "true");
    return all(big.map((x) => {
      const before = Number(small.get(key(x))!.r.textHeight), after = Number(x.r.textHeight);
      // The page header's case is as wide as a page, with its action at the far end at 100%, so stacking here comes from the text size.
      const first = small.get(key(x))!;
      const stacks = STACKS.includes(kind) ? x.r.stacked === "true" && (kind !== "page-header" || first.r.stacked === "false" && first.e.rect.width / first.dpi >= 640) : true;
      // WinUI can cap a title's line height at exactly 1.5 times its usual height.
      return { ok: Number(x.r.textScale) >= 2.2 && x.r.trimmed === "false" && after >= 1.5 * before && stacks, why: `${key(x)}: text ${before}→${after} px, trimmed ${x.r.trimmed}, stacked ${x.r.stacked ?? "n/a"}` };
    }), `${kind}s at text size 225%: words not cut off, grown${STACKS.includes(kind) ? ", side parts stacked" : ""}`);
  },
  // A list announces a new message politely (UIA Importance=Other, not an interruption), and none of the history it opened with.
  "announce.urgency": (kind) =>
    all(of("light", kind).map((x) => ({ ok: x.r.announce === "polite" && Number(x.r.notified) === 0, why: `${key(x)}: announces ${x.r.announce}, ${x.r.notified} announced at mount` })), `${kind}s announce politely, and none of the history they open with`),
  "contrast.text": (kind) => {
    const xs = (["light", "dark", "contrast"] as const).flatMap((s) => of(s, kind).map((x) => ({ ...x, s })));
    return all(xs.flatMap((x) => [
      ...(kind === "update-surface" ? [
        ...["title", "description", "quiet", "surface"].map((field) => ({ ok: /^#[\da-f]{8}$/i.test(x.r[field] ?? ""), why: `${x.s} ${key(x)} missing or invalid ${field} colour` })),
        ...["descriptionShown", "badge", "dot", "edgeShown", "barShown"].map((field) => ({ ok: ["true", "false"].includes(x.r[field] ?? ""), why: `${x.s} ${key(x)} missing or invalid ${field}` })),
        { ok: (x.r.barShown === "true") === Boolean(x.r.barName), why: `${x.s} ${key(x)} bar visibility disagrees with bar name` },
      ] : []),
      ...pairs(x.r).map(([what, fg, bg, min]) => ({ ok: ratio(fg, bg) >= min, why: `${x.s} ${key(x)} ${what} ${ratio(fg, bg).toFixed(2)}:1 (needs ${min}:1)` })),
      ...(x.e.sampled && x.r.fill && !x.r.fill.startsWith("#00") ? [{ ok: near(x.e.sampled, x.r.fill), why: `${x.s} ${key(x)} drew ${x.e.sampled}, reports ${x.r.fill}` }] : []),
      // A busy button draws a spinning ring in place of its words, so its middle row may hold no ink: its fill and pairs still count.
      ...(x.e.textLine && !String(x.e.itemStatus ?? "").startsWith("Busy ") ? [(({ ok, why }) => ({ ok, why: `${x.s} ${key(x)} words: ${why}` }))(wordsAsReported(x.e.textLine, x.r.fill!.startsWith("#00") ? x.r.behind! : x.r.fill!, x.r.label!))] : []),
    ]), `${kind} words at 4.5:1 and edges at 3:1 or better in light, dark and a contrast theme, and sampled fills and words matching the reports`);
  },
};

const rows = specs.flatMap((spec: any) =>
  (spec.claims as string[]).map((id) => {
    const claim = claims.find((c) => c.id === id);
    const check = checks[id];
    const r: Result = check ? check(spec.name) : { ok: false, detail: `core claims it for ${spec.name}, and Windows has no check yet` };
    return { component: spec.name, claim: id, tier: claim?.tier ?? "?", result: r.ok === null ? "not run" : r.ok ? "pass" : "fail", detail: r.detail };
  }),
);
/** One line per spec case, in the shape of the xUnit lines the cross-kit grid already reads: a case passes when every check that applies to it holds and at least one ran. */
const CASED = ["tabs", "tab-bar", "sidebar", "text-field", "otp-field", "checkbox", "switch", "item-group", "swipe-actions", "reorderable", "conversation-list", "select", "field", "message", "reaction-bar", "message-list", "composer", "table", "page-header", "sheet", "update-surface", "page", "two-pages", "centered"];
const caseLines = specs.filter((spec: any) => CASED.includes(spec.name)).flatMap((spec: any) =>
  (spec.cases as PanelCase[]).map((c) => {
    scope = `gallery.${spec.name}.${c.id}`;
    const results = (spec.claims as string[]).map((id) => checks[id]?.(spec.name) ?? { ok: false, detail: "no check" });
    if (spec.name === "sheet") results.push(all(SAME_TREE_SETTINGS.map((s) => {
      const problems = sheetCaseProblems(c as any, readings[s]?.panels[`sheet.${c.id}`], spec.properties.find((p: any) => p.name === "side")?.default);
      return { ok: problems.length === 0, why: `${c.id} under ${s}: ${problems.join("; ")}` };
    }), `${c.id} edge and slot words from the open sheet`));
    if (spec.name === "update-surface") {
      const id = scope;
      results.push(all(settings.map((s) => {
        const found = of(s, spec.name).filter((x) => x.e.automationId === id);
        return { ok: found.length === 1, why: `${id} has ${found.length} self-reports under ${s}` };
      }), `${id} has one self-report in every setting`));
    }
    scope = undefined;
    // The gallery draws no sheet for a case, so the checks that read the gallery find none; the case's own pane is judged here.
    if (spec.name === "sheet") { const wrong = panelProblems(c, reading(BASE, spec.name, c.id)?.tree); results.push({ ok: wrong.length === 0, detail: wrong.join("; ") }); }
    const ok = results.every((r) => r.ok !== false) && results.some((r) => r.ok === true);
    return { ok, line: `${ok ? "Passed" : "Failed"} Ouro.Claims.Each_spec_case_holds(name: "${spec.name}/${c.id}")`, why: results.filter((r) => r.ok === false).map((r) => r.detail).join("; ") };
  }),
);
await writeFile(join(dir, "cases.json"), `${JSON.stringify(caseLines, null, 2)}\n`);
const table = ["| Component | Claim | Tier | Windows | Evidence |", "| --- | --- | --- | --- | --- |", ...rows.map((r) => `| ${r.component} | \`${r.claim}\` | ${r.tier} | ${r.result} | ${r.detail.replace(/\|/g, "\\|")} |`)].join("\n");
await writeFile(join(dir, "claims.json"), `${JSON.stringify(rows, null, 2)}\n`);
await writeFile(join(dir, "claims.md"), `## Core's claims on Windows\n\n${table}\n`);
process.stdout.write(`${table}\n`);
process.stdout.write(`${caseLines.map((c) => (c.ok ? c.line : `${c.line}\n  ${c.why}`)).join("\n")}\n`);
process.exit(rows.some((r) => r.result !== "pass") || caseLines.some((c) => !c.ok) ? 1 : 0);
