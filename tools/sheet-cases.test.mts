import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { test } from "node:test";
import { SAME_TREE_SETTINGS } from "../vendor/core/ouro-same-tree.mts";
import { sheetCaseProblems } from "./sheet-cases.mts";

const spec = JSON.parse(await readFile(new URL("../vendor/core/components/sheet.spec.json", import.meta.url), "utf8"));
const plan = JSON.parse(await readFile(new URL("./walk/keys.json", import.meta.url), "utf8"));
const node = (id: string, role: string, name: string) => ({ id, automationId: id, role, name, states: [], actions: [], focusable: role === "Button", children: [] });
const host = { x: 10, y: 30, width: 1000, height: 700 };
const boxes: Record<string, typeof host> = {
  bottom: { x: 10, y: 530, width: 1000, height: 200 },
  right: { x: 626, y: 30, width: 384, height: 700 },
};
const panels = Object.fromEntries(spec.cases.map((c: any) => {
  const at = `case.sheet.${c.id}`;
  const slots = Object.entries(c.slots ?? {}).flatMap(([slot, words]) =>
    (words as string).split(", ").map((word, i) => node(i ? `slot.${slot}.${i + 1}` : `slot.${slot}`, "Button", word)));
  const close = node("close", "Button", "Close");
  const tree = { ...node(at, "Pane", c.props.title), focusable: c.agent.focusable, children: [{ ...node("title", "Text", c.props.title), states: ["heading Level2"] }, ...slots, close] };
  // A list of rows is one Tab stop, its first.
  const stops = slots.filter((n) => !/\.\d+$/.test(n.id));
  const forward = [...stops, close].map((n) => ({ ...n, case: at, slot: n.id.startsWith("slot.") ? n.id.slice(5) : null }));
  return [`sheet.${c.id}`, { tree, bounds: { host, sheet: boxes[c.props.side] }, focusOnOpening: forward[0], forward, back: [...forward].reverse() }];
}));

async function lines(readings: typeof panels): Promise<Record<string, string>> {
  const dir = await mkdtemp(join(tmpdir(), "sheet-cases-"));
  try {
    const keys = plan.scenarios.filter((s: any) => s.component === "sheet" && s.do).flatMap((s: any) =>
      Object.keys(s.cases).map((on) => ({ component: "sheet", on, says: s.says, ok: true, steps: [{ step: "done", got: "done" }] })));
    await writeFile(join(dir, "keys.json"), JSON.stringify(keys));
    for (const setting of SAME_TREE_SETTINGS)
      await writeFile(join(dir, `tree-${setting}.json`), JSON.stringify({ trees: {}, forward: [], back: [], panels: readings, faults: {} }));
    try { execFileSync(process.execPath, ["tools/claims.mts", dir], { stdio: "ignore" }); } catch { /* Other components have no evidence in this fixture. */ }
    const cases = JSON.parse(await readFile(join(dir, "cases.json"), "utf8"));
    return Object.fromEntries(cases.filter((c: any) => c.line.includes('"sheet/')).map((c: any) => [c.line.match(/sheet\/([^"]+)/)[1], c.ok ? "pass" : "fail"]));
  } finally { await rm(dir, { recursive: true, force: true }); }
}

test("the existing case lines isolate each Sheet fault", async () => {
  const good = Object.fromEntries(spec.cases.map((c: any) => [c.id, "pass"]));
  assert.deepEqual(await lines(panels), good);
  const left = structuredClone(panels);
  left["sheet.beside-page"].bounds.sheet.x = host.x;
  assert.deepEqual(await lines(left), { ...good, "beside-page": "fail" });
  const right = structuredClone(panels);
  right["sheet.save-to-cookbook"].bounds.sheet = boxes.right;
  assert.deepEqual(await lines(right), { ...good, "save-to-cookbook": "fail" });
  const words = structuredClone(panels);
  words["sheet.save-to-cookbook"].tree.children.find((n: any) => n.automationId === "slot.footer").name = "Delete";
  assert.deepEqual(await lines(words), { ...good, "save-to-cookbook": "fail" });
  const row = structuredClone(panels);
  row["sheet.scrolling-cookbooks"].tree.children = row["sheet.scrolling-cookbooks"].tree.children.filter((n: any) => n.name !== "Supper");
  assert.deepEqual(await lines(row), { ...good, "scrolling-cookbooks": "fail" });
  const name = structuredClone(panels);
  name["sheet.beside-page"].tree.name = "";
  assert.deepEqual(await lines(name), { ...good, "beside-page": "fail" });
});

test("unreadable and ambiguous bounds, and a missing slot, fail closed", () => {
  const c = spec.cases[0];
  const panel = structuredClone(panels[`sheet.${c.id}`]);
  assert.ok(sheetCaseProblems(c, { ...panel, bounds: null }).length);
  assert.ok(sheetCaseProblems(c, { ...panel, bounds: { host, sheet: host } }).length);
  panel.tree.children = panel.tree.children.filter((n: any) => n.automationId !== "slot.content");
  assert.ok(sheetCaseProblems(c, panel).some((p) => p.startsWith("content ")));
  const beside = structuredClone(panels["sheet.beside-page"]);
  assert.deepEqual(sheetCaseProblems({ props: {} }, beside, "right"), []);
  assert.ok(sheetCaseProblems({ props: {} }, beside).length);
});
