// The Windows checks are shared out over several jobs, and a step runs only in the part its `if` names. A part that is misspelled, or a result nobody
// looks at, would leave checks out while everything stays green.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";

const workflow = readFileSync(new URL("../.github/workflows/ci.yml", import.meta.url), "utf8");
const job = (name: string) => workflow.match(new RegExp(`^  ${name}:\\n(?:(?:    .*)?\\n)*`, "m"))![0];
const parts = job("windows-part");
const judge = job("windows");

test("every part a step names is one that runs, and every part has steps", () => {
  const run = parts.match(/part: \[(.+)\]/)![1].split(", ").sort();
  const named = [...new Set([...parts.matchAll(/matrix\.part == '([^']+)'/g)].map((m) => m[1]))].sort();
  assert.deepEqual(named, run);
});

test("the two parts of the keys leave no component out", () => {
  const cuts = [...parts.matchAll(/keys\.json (until|from) (\S+)/g)].map((m) => [m[1], m[2]]);
  assert.deepEqual(cuts, [["until", cuts[0][1]], ["from", cuts[0][1]]]);
});

test("the check a merge needs runs after a part fails, and fails with it", () => {
  assert.match(judge, /^    needs: windows-part$/m);
  assert.match(judge, /^    if: always\(\)$/m);
  assert.match(judge, /if: always\(\)\n\s+env:\n\s+RESULT: \$\{\{ needs\.windows-part\.result \}\}\n\s+run: \|\n.*\n\s+\[ "\$RESULT" = success \] \|\| \{.*exit 1; \}/);
});
