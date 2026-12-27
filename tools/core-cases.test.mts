// Core's published cases for two of its must claims, run here against the comparison and naming rule this repository vendors by
// hash: theme.same-tree (same-tree.cases.json) and name.well-formed (accessible-names.cases.json). tools/claims.mts judges the
// running app with the same two files.
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { test } from "node:test";
import { nameProblems } from "../vendor/core/ouro-accessible-name.mts";
import { SAME_TREE_SETTINGS, caseReadings, treeDifferences } from "../vendor/core/ouro-same-tree.mts";

const cases = async (file: string) => JSON.parse(await readFile(new URL(`../vendor/core/${file}`, import.meta.url), "utf8"));

const trees = await cases("same-tree.cases.json");
test("the settings core's cases name are the ones the comparison asks for", () => assert.deepEqual(trees.settings, [...SAME_TREE_SETTINGS]));
for (const c of trees.cases) test(`same tree: ${c.why}`, () => assert.deepEqual(treeDifferences(caseReadings(c)), c.differences));

const names = await cases("accessible-names.cases.json");
for (const c of names.cases) test(`name: ${c.why}`, () => assert.deepEqual(nameProblems(c.name, c.visible), c.problems));
