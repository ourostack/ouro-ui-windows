// A case file can stay at the core release the C# here passes while the rest moves on, and is still checked against it.
import assert from "node:assert/strict";
import { test } from "node:test";
import { entryFor, fixCommand, fixFor, keptProblems, ownTagProblems, releaseProblems } from "../scripts/provenance-release.mjs";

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

test("a case file with its own tag is compared with that release", async () => assert.deepEqual(await releaseProblems(record({ coreTag: "v1.0.0" }), manifest, map), []));

test("a held case file that isn't its own release's fails, and so does an old one with no tag of its own", async () => {
  const held = await releaseProblems(record({ coreTag: "v1.0.0", sha256: "edited" }), manifest, map);
  assert.equal(held.length, 1);
  assert.match(held[0], /recorded hash isn't v1\.0\.0's/);
  const untagged = await releaseProblems(record({}), manifest, map);
  assert.equal(untagged.length, 1);
  assert.match(untagged[0], /recorded hash isn't v2\.0\.0's/);
});

test("a release core doesn't have is a finding", async () => assert.deepEqual(await releaseProblems(record({ coreTag: "v9.0.0" }), manifest, map), ["v9.0.0: 404"]));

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

test("while a case file waits, a printed fix keeps it there, and a waiting file that is wrong is put back by hand", () => {
  const waiting = record({ coreTag: "v1.0.0" });
  assert.equal(fixFor(waiting, map, CODE), "Fix: node scripts/provenance.mjs update v2.0.0 --keep-cases");
  assert.equal(fixFor(waiting, map, TURN), "Fix: put back dist/hx/turn.cases.json and its hash from ouro-ui-core v1.0.0");
  const together = record({ coreTag: "v2.0.0" });
  assert.equal(fixFor(together, map, TURN), "Fix: node scripts/provenance.mjs update v2.0.0");
  waiting.files[CODE] = { ...waiting.files[CODE], coreTag: "v1.0.0" } as never;
  assert.ok(ownTagProblems(waiting, map)[0].endsWith(fixCommand(waiting)));
});

test("--keep-cases refuses a kept file that is wrong in any way, and lets the update repair any other", async () => {
  const good = record({ coreTag: "v1.0.0" });
  good.files[CODE].sha256 = "wrong";
  const here = (turn?: string) => (file: string) => (file === TURN ? turn : undefined);
  assert.deepEqual(await keptProblems(good, map, here("old turn"), manifest), []);
  const wrong: [object, string | undefined, RegExp][] = [
    [{}, "edited", /differs from v1\.0\.0's/],
    [{}, undefined, /missing/],
    [{ sha256: "edited" }, "edited", /recorded hash isn't v1\.0\.0's/],
    [{ from: "dist/hx/other.json" }, "old turn", /recorded from dist\/hx\/other\.json/],
    [{ coreTag: "main" }, "old turn", /not a release/],
  ];
  for (const [change, bytes, says] of wrong) {
    const problems = await keptProblems(record({ coreTag: "v1.0.0", ...change }), map, here(bytes), manifest);
    assert.equal(problems.length, 1);
    assert.match(problems[0], says);
    assert.doesNotMatch(problems[0], /provenance\.mjs update/);
  }
  const unrecorded = record({});
  delete (unrecorded.files as Record<string, unknown>)[TURN];
  assert.match((await keptProblems(unrecorded, map, here("old turn"), manifest))[0], /its release isn't known/);
});

test("the specs of the Item, the page, the two pages and the centred group can have a release of their own, and no other component's can", () => {
  const spec = (name: string) => {
    const here = `vendor/core/components/${name}.spec.json`;
    return ownTagProblems({ coreTag: "v2.0.0", files: { [here]: { coreTag: "v1.0.0" } } }, { [here]: `dist/hx/components/${name}.spec.json` });
  };
  for (const name of ["item", "page", "two-pages", "centered"]) assert.deepEqual(spec(name), []);
  assert.match(spec("button")[0], /has a coreTag of its own/);
});
