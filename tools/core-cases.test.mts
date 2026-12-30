// Core's published cases for what this repository vendors by hash, run against it here: its behaviour comparison (replay.cases.json), its screen comparison
// (same-screen.cases.json), and two of its must claims, theme.same-tree (same-tree.cases.json) and name.well-formed (accessible-names.cases.json).
// tools/claims.mts judges the running app with those claims' two files.
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { test } from "node:test";
import { nameProblems } from "../vendor/core/ouro-accessible-name.mts";
import { SAME_TREE_SETTINGS, caseReadings, treeDifferences } from "../vendor/core/ouro-same-tree.mts";
import { replayDifferences } from "../vendor/core/ouro-replay.mts";
import { compareScreens } from "../vendor/core/ouro-same-screen.mts";
import { tagOf } from "../scripts/provenance-release.mjs";

const cases = async (file: string) => JSON.parse(await readFile(new URL(`../vendor/core/${file}`, import.meta.url), "utf8"));

const trees = await cases("same-tree.cases.json");
test("the settings core's cases name are the ones the comparison asks for", () => assert.deepEqual(trees.settings, [...SAME_TREE_SETTINGS]));
for (const c of trees.cases) test(`same tree: ${c.why}`, () => assert.deepEqual(treeDifferences(caseReadings(c)), c.differences));

const replays = await cases("replay.cases.json");
for (const c of replays.cases) test(`replay: ${c.why}`, () => assert.deepEqual(replayDifferences(c, c.observed), c.differences));

const screens = await cases("same-screen.cases.json");
for (const c of screens.cases)
  test(`same screen: ${c.why}`, () => assert.deepEqual(compareScreens(c.web, c.native, c.allow, c.today), { differences: c.differences, unused: c.unused ?? [] }));

// OuroAccessibleName.cs passes these cases too, so they can stay at the release it passes while core's file moves on.
// Core's own CI holds its file to its own release's cases.
const recorded = JSON.parse(await readFile(new URL("../core-provenance.json", import.meta.url), "utf8"));
const [namesTag, codeTag] = ["accessible-names.cases.json", "ouro-accessible-name.mts"].map((file) => tagOf(recorded, `vendor/core/${file}`));
const skip = namesTag !== codeTag && `the cases are core ${namesTag}'s and the file is ${codeTag}'s`;
const names = await cases("accessible-names.cases.json");
for (const c of names.cases) test(`name: ${c.why}`, { skip }, () => assert.deepEqual(nameProblems(c.name, c.visible), c.problems));
