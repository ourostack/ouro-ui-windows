// Faults core's comparison with web lets through, because each lands where Windows differs from web on purpose. tools/journey.mts must catch them.
import assert from "node:assert/strict";
import { test } from "node:test";
import type { ScreenNode } from "../vendor/core/ouro-same-screen.mts";
import { acceptedReading, changes } from "./journey.mts";

const accepted = await acceptedReading();
const title = "Lemon orzo";
const after = (change: (nodes: ScreenNode[]) => ScreenNode[]) =>
  changes(accepted, { ...accepted, steps: Object.fromEntries(Object.entries(accepted.steps).map(([step, nodes]) => [step, change(structuredClone(nodes) as ScreenNode[])])) });
const boxed = (role: string, box: Partial<ScreenNode["box"]>) => (nodes: ScreenNode[]) =>
  nodes.map((n) => (n.role === role && n.name === title ? { ...n, box: { ...n.box, ...box } } : n));

test("the accepted reading has no differences from itself", () => assert.deepEqual(after((nodes) => nodes), []));
for (const [fault, change] of [
  ["a row's button is 1 × 1 in the corner", boxed("button", { x: 0, y: 0, width: 1, height: 1 })],
  ["a row is 10 high", boxed("listitem", { height: 10 })],
  ["a list item has the wrong name", (nodes) => nodes.map((n) => (n.role === "listitem" && n.name === title ? { ...n, name: "Row" } : n))],
  ["a row's title isn't drawn", (nodes) => nodes.filter((n) => !(n.role === "text" && n.name === title))],
  ["the list sits 40 lower", (nodes) => nodes.map((n) => (n.box.y >= 130 ? { ...n, box: { ...n.box, y: n.box.y + 40 } } : n))],
] as [string, (nodes: ScreenNode[]) => ScreenNode[]][])
  test(`caught: ${fault}`, () => assert.notDeepEqual(after(change), []));
