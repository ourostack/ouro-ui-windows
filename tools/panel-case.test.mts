import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { test } from "node:test";
import { panelProblems, type PanelCase, type PanelNode } from "./panel-case.mts";

const { cases } = JSON.parse(await readFile(new URL("../vendor/core/components/sheet.spec.json", import.meta.url), "utf8")) as { cases: PanelCase[] };
const node = (role: string, name: string, more: Partial<PanelNode> = {}): PanelNode => ({ automationId: "", role, name, states: [], focusable: false, children: [], ...more });
/** The pane tools/walk reads when the sheet is right, with the app's own Save button in its footer. */
const pane = (c: PanelCase) => node("Pane", c.agent.name, { focusable: c.agent.focusable, children: [
  node("Text", c.agent.name, { states: ["heading Level2"] }), node("Button", "Save", { automationId: "slot.footer" }), node("Button", "Close", { children: [node("Text", "Close")] }),
] });

for (const c of cases) {
  const right = pane(c);
  const [title, save, close] = right.children as [PanelNode, PanelNode, PanelNode];
  test(`sheet/${c.id}: the right pane has no problems`, () => assert.deepEqual(panelProblems(c, right), []));
  for (const [what, tree] of Object.entries({
    "no name": { ...right, name: "" },
    "the wrong role": { ...right, role: "Custom" },
    "the wrong focus": { ...right, focusable: !right.focusable },
    "a title that is no heading": { ...right, children: [{ ...title, states: [] }, save, close] },
    "no Close button": { ...right, children: [title, save] },
    "no reading": undefined,
  })) test(`sheet/${c.id}: ${what} is a problem`, () => assert.equal(panelProblems(c, tree).length, 1));
}
