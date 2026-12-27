import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { mkdirSync, mkdtempSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { test } from "node:test";
import { addsApi, decide, listing, nextVersion } from "../scripts/next-release.mts";

const HOUR = 3600_000;
const START = Date.parse("2026-01-01T00:00:00Z");

/** A repository released as v0.1.0, with one commit an hour after that for each [title, file, text]. */
function repository(...changes: [string, string, string][]) {
  const at = mkdtempSync(join(tmpdir(), "next-release-"));
  let hour = 0;
  const git = (...args: string[]) => {
    const date = new Date(START + hour * HOUR).toISOString();
    const env = { ...process.env, GIT_AUTHOR_DATE: date, GIT_COMMITTER_DATE: date, GIT_CONFIG_GLOBAL: "/dev/null", GIT_CONFIG_NOSYSTEM: "1" };
    return execFileSync("git", ["-c", "user.name=t", "-c", "user.email=t@example.com", ...args], { cwd: at, encoding: "utf8", env });
  };
  const commit = (title: string, file: string, text: string) => {
    mkdirSync(dirname(join(at, file)), { recursive: true });
    writeFileSync(join(at, file), text);
    git("add", "-A");
    git("commit", "-qm", title);
    return git("rev-parse", "HEAD").trim();
  };
  git("init", "-qb", "main");
  commit("Start", "src/Kit/A.cs", "public class A { }\n");
  git("tag", "v0.1.0");
  const shas = changes.map((change) => (hour++, commit(...change)));
  return { git, shas, decide: (green: string[], now = START) => decide(git, "v0.1.0", "main", new Set(green), now) };
}

const fix: [string, string, string] = ["A fix (#1)", "src/Kit/B.cs", "class B { }\n"];
const readme: [string, string, string] = ["README words (#2)", "README.md", "words\n"];

test("the newest passed commit is released, with the titles of what apps get", () => {
  const r = repository(fix, readme);
  const next = r.decide(r.shas);
  assert.deepEqual([next.action, next.sha, next.tag, next.notes], ["release", r.shas[1], "v0.1.1", "- A fix (#1)"]);
});

test("a commit that hasn't passed is left for later, and an older one that has is released", () => {
  const r = repository(fix, ["Another (#3)", "src/Kit/C.cs", "class C { }\n"]);
  assert.equal(r.decide([r.shas[0]]).sha, r.shas[0]);
  assert.equal(r.decide([]).action, "none");
});

test("the README, a test, a tool or the sample alone releases nothing, however long it waits", () => {
  const r = repository(readme, ["Tests", "tests/T.cs", "public class T { }\n"], ["Tools", "tools/x.ps1", "x\n"], ["Sample", "samples/S.cs", "public class S { }\n"]);
  const next = r.decide(r.shas, START + 100 * HOUR);
  assert.deepEqual([next.action, next.overdue], ["none", 0]);
});

test("a change that was taken back releases nothing", () => {
  const r = repository(["Change", "src/Kit/A.cs", "public class Z { }\n"], ["Back", "src/Kit/A.cs", "public class A { }\n"]);
  assert.equal(r.decide(r.shas).action, "none");
});

test("work that waits too long says why, and what waits less doesn't", () => {
  const r = repository(fix);
  assert.equal(r.decide([], START + 3 * HOUR).overdue, 0);
  const late = r.decide([], START + 5 * HOUR);
  assert.equal(late.overdue, 4);
  assert.match(late.why, /no commit with it has passed CI/);
});

test("a version tag with no release stops the next one, and is named", () => {
  const r = repository(fix);
  r.git("tag", "v0.2.0");
  const next = r.decide(r.shas, START + 9 * HOUR);
  assert.equal(next.action, "none");
  assert.match(next.why, /v0\.2\.0 has no release/);
});

test("new public API or Breaking: raises the minor version while the kit is 0.x", () => {
  const added = "+    public string? RowMenu { get; set; }\n";
  assert.equal(nextVersion("v0.12.1", ["Fix"], "+    private int x;\n"), "0.12.2");
  assert.equal(nextVersion("v0.12.1", ["Fix"], added), "0.13.0");
  assert.equal(nextVersion("v0.12.1", ["Breaking: Row is gone (#9)"], ""), "0.13.0");
  assert.equal(nextVersion("v1.2.3", ["Breaking: Row is gone (#9)"], ""), "2.0.0");
  assert.equal(nextVersion("v1.2.3", ["Fix"], added), "1.3.0");
});

test("a moved line, a new body or an override isn't new API; a new parameter is", () => {
  assert.equal(addsApi("-    public int A { get; set; }\n+        public int A { get => a; set => a = value; }\n"), false);
  assert.equal(addsApi("-    public const string V = \"1\";\n+    public const string V = \"2\";\n"), false);
  assert.equal(addsApi("+    public override string ToString() => name;\n"), false);
  assert.equal(addsApi("-    public void F(int a = 1)\n+    public void F(int a = 1, int b = 2)\n"), true);
});

const out = (tag: string, hours: number) => ({ tag, published: START + hours * HOUR });
const both = (...versions: string[]) => [versions, versions];

test("a release nuget.org hasn't listed is named after 3 hours, not after one", () => {
  const releases = [out("v0.2.0", 0), out("v0.1.0", -50)];
  assert.deepEqual(listing(releases, both("0.1.0"), START + HOUR), { unlisted: "", settled: false });
  assert.deepEqual(listing(releases, both("0.1.0"), START + 3 * HOUR), { unlisted: "v0.2.0", settled: false });
  assert.deepEqual(listing(releases, both("0.1.0", "0.2.0"), START + 9 * HOUR), { unlisted: "", settled: true });
});

test("one package listed isn't enough, and a newer version listed is", () => {
  assert.equal(listing([out("v0.2.0", 0)], [["0.2.0"], ["0.1.0"]], START + 4 * HOUR).unlisted, "v0.2.0");
  assert.deepEqual(listing([out("v0.2.0", 0)], both("0.1.0", "0.10.0"), START + 4 * HOUR), { unlisted: "", settled: true });
});

test("releases that keep coming don't hide that none is listed", () => {
  const releases = [out("v0.4.0", 4), out("v0.3.0", 2), out("v0.2.0", 0)];
  assert.equal(listing(releases, both("0.1.0"), START + 4 * HOUR).unlisted, "v0.2.0");
});

test("a nuget.org that doesn't answer says nothing either way", () => {
  assert.deepEqual(listing([out("v0.2.0", 0)], null, START + 9 * HOUR), { unlisted: "", settled: false });
});
