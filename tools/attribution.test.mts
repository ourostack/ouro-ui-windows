// Ouro Current may author an update here, and nobody else may use its name (scripts/attribution.mjs).
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import { GITHUB, main, MAINTAINER, OURO_CURRENT, problems } from "../scripts/attribution.mjs";

const update = { sha: "a".repeat(40), authorName: "ouro-current[bot]", authorEmail: OURO_CURRENT, committerName: "GitHub", committerEmail: GITHUB, message: "Update to Ouro UI core v1.17.1" };
const fields = (commit: object, prAuthor?: string) => problems([{ ...update, ...commit }], { prAuthor }).map((problem: { field: string }) => problem.field);

test("an update Ouro Current wrote passes only on a pull request it opened, in a commit GitHub made", () => {
  assert.deepEqual(fields({}, "ouro-current[bot]"), []);
  assert.deepEqual(fields({}, "arimendelow"), ["author"]);
  assert.deepEqual(fields({}), ["author"]);
  assert.deepEqual(fields({ authorName: "Claude" }, "ouro-current[bot]"), ["author"]);
  assert.deepEqual(fields({ committerName: MAINTAINER.name, committerEmail: MAINTAINER.email }, "ouro-current[bot]"), ["author"]);
});

test("on Ouro Current's pull request, another bot and a line that credits an AI tool still fail", () => {
  assert.deepEqual(fields({ authorName: "copilot-swe-agent[bot]", authorEmail: "198982749+Copilot@users.noreply.github.com" }, "ouro-current[bot]"), ["author"]);
  assert.deepEqual(fields({ message: "Update\n\nCo-authored-by: Claude <noreply@anthropic.com>" }, "ouro-current[bot]"), ["message line 3"]);
});

test("the command reads who opened the pull request, which the workflow gives it", () => {
  const record = [update.sha, update.authorName, update.authorEmail, update.committerName, update.committerEmail, update.message].join("\x1f") + "\x1e";
  const git = (args: string[]) => (args.includes("log") ? record : "");
  const status = (prAuthor: string) => main(["base", "head"], { git, log: () => {}, prAuthor });
  assert.equal(status("ouro-current[bot]"), 0);
  assert.equal(status("arimendelow"), 1);
  const workflow = readFileSync(new URL("../.github/workflows/ci.yml", import.meta.url), "utf8");
  assert.match(workflow, /PR_AUTHOR: \$\{\{ github\.event\.pull_request\.user\.login \}\}\n\s+run: node scripts\/attribution\.mjs/);
});
