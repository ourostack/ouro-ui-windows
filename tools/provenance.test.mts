// A case file can stay at the core release the C# here passes while the rest moves on, and is still checked against it.
import assert from "node:assert/strict";
import { test } from "node:test";
import { entryFor, ownTagProblems, releaseProblems } from "../scripts/provenance-release.mjs";

const TURN = "vendor/core/turn.cases.json";
const CODE = "vendor/core/ouro-turn.mts";
const map = { [TURN]: "dist/hx/turn.cases.json", [CODE]: "dist/hx/ouro-turn.mts" };
const releases: Record<string, Record<string, string>> = {
  "v1.0.0": { [map[TURN]]: "old turn", [map[CODE]]: "old code" },
  "v2.0.0": { [map[TURN]]: "new turn", [map[CODE]]: "new code" },
};
const manifest = async (tag: string) => {
  if (!releases[tag]) throw new Error(`${tag}: 404`);
  return releases[tag];
};
const record = (turn: object) => ({ coreTag: "v2.0.0", files: { [CODE]: { from: map[CODE], sha256: "new code" }, [TURN]: { from: map[TURN], sha256: "old turn", ...turn } } });

test("a case file with its own tag is compared with that release", async () => assert.deepEqual(await releaseProblems(record({ coreTag: "v1.0.0" }), manifest), []));

test("a held case file that isn't its own release's fails, and so does an old one with no tag of its own", async () => {
  const held = await releaseProblems(record({ coreTag: "v1.0.0", sha256: "edited" }), manifest);
  assert.equal(held.length, 1);
  assert.match(held[0], /recorded hash isn't v1\.0\.0's/);
  const untagged = await releaseProblems(record({}), manifest);
  assert.equal(untagged.length, 1);
  assert.match(untagged[0], /recorded hash isn't v2\.0\.0's/);
});

test("a release core doesn't have is a finding", async () => assert.deepEqual(await releaseProblems(record({ coreTag: "v9.0.0" }), manifest), ["v9.0.0: 404"]));

test("only a case file the C# must pass can have its own tag, and only a release", () => {
  const recorded = record({ coreTag: "main" });
  recorded.files[CODE] = { ...recorded.files[CODE], coreTag: "v1.0.0" } as never;
  const problems = ownTagProblems(recorded, map);
  assert.equal(problems.length, 2);
  assert.ok(problems.some((p: string) => p.startsWith(`${CODE}: has a coreTag of its own`)));
  assert.ok(problems.some((p: string) => p.startsWith(`${TURN}: its coreTag is "main"`)));
});

test("a case file that tests core's own code can't wait, because that code moves", () => {
  for (const name of ["same-tree", "replay", "same-screen"]) {
    const here = `vendor/core/${name}.cases.json`;
    assert.equal(ownTagProblems({ coreTag: "v2.0.0", files: { [here]: { coreTag: "v1.0.0" } } }, { [here]: `dist/hx/${name}.cases.json` }).length, 1);
  }
});

test("an update moves a file's own tag with it, and gives none to a file without one", () => {
  assert.deepEqual(entryFor({ coreTag: "v1.0.0" }, "dist/a", "v2.0.0", "h"), { from: "dist/a", coreTag: "v2.0.0", sha256: "h" });
  assert.deepEqual(entryFor({}, "dist/a", "v2.0.0", "h"), { from: "dist/a", sha256: "h" });
});
