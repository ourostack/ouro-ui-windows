import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { chmodSync, existsSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { test } from "node:test";

// Runs the `report` job's own script, with a stand-in for gh that keeps what it was asked to write.
const workflow = readFileSync(new URL("../.github/workflows/release.yml", import.meta.url), "utf8");
const script = workflow.slice(workflow.indexOf("\n  report:")).split("      - run: |\n")[1].replace(/^ {10}/gm, "");

const quiet = { RESULTS: "success skipped", OVERDUE: "0", WHY: "", UNLISTED: "", SETTLED: "false" };

/** What the script wrote to GitHub, when `open` is the text of the issue that is open, if one is. */
function report(asked: Partial<typeof quiet>, open?: string): string {
  const at = mkdtempSync(join(tmpdir(), "release-report-"));
  const wrote = join(at, "wrote");
  writeFileSync(join(at, "gh"), `#!/bin/bash
case "$1 $2" in
  "issue list") printf '%s' "$ISSUE" ;;
  "issue view") printf '%s' "$SAID" ;;
  *) printf '%s\\n' "$*" >> "$WROTE" ;;
esac
`);
  chmodSync(join(at, "gh"), 0o755);
  const env = { ...process.env, ...quiet, ...asked, PATH: `${at}:${process.env.PATH}`, WROTE: wrote, ISSUE: open === undefined ? "" : "7", SAID: open ?? "", TITLE: "T", RUN: "the-run" };
  execFileSync("bash", ["-eo", "pipefail", "-c", script], { env });
  return existsSync(wrote) ? readFileSync(wrote, "utf8") : "";
}

test("nothing to say writes nothing, with or without an open issue", () => {
  assert.equal(report({}), "");
  assert.equal(report({}, "The run says which step stopped"), "");
  assert.equal(report({ SETTLED: "true" }), "");
});

test("a failed step, or work that waited too long, opens the issue once", () => {
  assert.match(report({ RESULTS: "success failure" }), /^issue create .*which step stopped: the-run/);
  assert.match(report({ RESULTS: "failure skipped" }), /^issue create /);
  assert.match(report({ OVERDUE: "5", WHY: "no commit passed" }), /^issue create .*waited 5 hours, because no commit passed/);
  assert.equal(report({ RESULTS: "success failure" }, "The run says"), "");
});

test("a release nuget.org doesn't list opens the issue, or is added once to one open for another reason", () => {
  assert.match(report({ UNLISTED: "v0.2.0" }), /^issue create .*nuget\.org hasn't listed v0\.2\.0 or/);
  assert.match(report({ UNLISTED: "v0.2.0" }, "The run says"), /^issue comment 7 .*hasn't listed v0\.2\.0 or/);
  assert.equal(report({ UNLISTED: "v0.2.0" }, "nuget.org hasn't listed v0.2.0 or anything newer"), "");
});

test("two problems at once are told in one issue, a blank line apart", () => {
  assert.match(report({ OVERDUE: "5", WHY: "no commit passed", UNLISTED: "v0.2.0" }), /^issue create .*\(the-run\)\)\.\n\nnuget\.org hasn't listed v0\.2\.0/);
});

test("the issue closes when a release goes out or all is settled, and never while one isn't listed", () => {
  assert.match(report({ RESULTS: "success success" }, "The run says"), /^issue close 7 .*went out/);
  assert.match(report({ SETTLED: "true" }, "The run says"), /^issue close 7 .*lists the newest/);
  assert.equal(report({ RESULTS: "success success", UNLISTED: "v0.2.0" }, "nuget.org hasn't listed v0.2.0 or anything newer"), "");
});
