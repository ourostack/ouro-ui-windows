#!/usr/bin/env node
// Decides Ouro UI for Windows' next release, for .github/workflows/release.yml.
//
//   node scripts/next-release.mts decide   prints the decision as JSON (needs gh, GITHUB_REPOSITORY and a clone with tags)
//
// It releases the newest commit on main whose own CI run passed, however much has merged since. A change to the README, a test, a tool or
// the sample alone releases nothing. The version follows what changed since the last release: a pull request titled `Breaking:` or new
// public API raises the minor version while the kit is 0.x, and anything else the patch. From 1.0 on, `Breaking:` raises the major one.
// The same idea as ouro-ui-apple's scripts/next-release.py.
import { execFileSync } from "node:child_process";
import { pathToFileURL } from "node:url";

/** Core's generators, which the Ouro.Actions package carries. */
const GENERATORS = ["ouro-actions", "ouro-actions-windows", "ouro-a2ui-catalog", "ouro-a2ui", "ouro-composed", "ouro-mcp-app"].map((name) => `vendor/core/${name}.mts`);
/** What an app gets from a release: the two packages, and the specs attached to it. */
export const SHIPPED = ["src", "Directory.Build.props", "vendor/core/components", ...GENERATORS];
/** How long merged work, or a release nuget.org doesn't list, may wait before an issue says so. A judgment: CI on main and the release take under
 * an hour together, and nuget.org has taken 5 to 35 minutes to list one. */
export const OVERDUE_HOURS = 3;

/** The packages nuget.org has to list before an app can install a release. */
export const PACKAGES = ["ouro.actions", "ouro.ui.windows"];

export type Decision = { action: "release" | "none"; sha: string; tag: string; newest: string; notes: string; waiting: boolean; overdue: number; why: string };
export type Listing = { unlisted: string; settled: boolean };
type Git = (...args: string[]) => string;

const lines = (text: string) => text.split("\n").filter(Boolean);
const parts = (tag: string) => tag.replace(/^v/, "").split(".").map(Number);
const newer = (a: string, b: string) => {
  const [x, y] = [parts(a), parts(b)];
  const at = x.findIndex((n, i) => n !== y[i]);
  return at >= 0 && x[at] > y[at];
};

/** A public C# declaration without its body or value. */
function declaration(line: string): string {
  const head = line.split(/\s*\{|\s=>/)[0].replace(/;\s*$/, "");
  return (head.includes("(") ? head : head.split(" = ")[0]).trim();
}

/** Whether a diff of C# files declares something apps can use that it doesn't also take away, as a moved line does. An override is not new. */
export function addsApi(diff: string): boolean {
  const found = [...diff.matchAll(/^([+-])\s*((?:\[[^\]]*\]\s*)*public\s+(?!override\b|sealed override\b).*)$/gm)].map((m) => [m[1], declaration(m[2])]);
  const gone = new Set(found.filter(([sign]) => sign === "-").map(([, text]) => text));
  return found.some(([sign, text]) => sign === "+" && !gone.has(text));
}

export function nextVersion(newest: string, titles: string[], diff: string): string {
  const [major, minor, patch] = parts(newest);
  const breaking = titles.some((title) => title.startsWith("Breaking:"));
  if (breaking && major > 0) return `${major + 1}.0.0`;
  return breaking || addsApi(diff) ? `${major}.${minor + 1}.0` : `${major}.${minor}.${patch + 1}`;
}

/**
 * What nuget.org has yet to list. It accepts a package first and checks it afterwards, so an accepted one can still never appear (#125).
 * `listed` is the versions of each package, or null when nuget.org didn't answer. `unlisted` is the oldest release that has waited too long
 * with nothing newer listed either; `settled` says the newest release, or a newer version, can be installed.
 */
export function listing(releases: { tag: string; published: number }[], listed: string[][] | null, now: number): Listing {
  if (!listed || !releases.length) return { unlisted: "", settled: false };
  const reached = (tag: string) => listed.every((versions) => versions.some((v) => /^\d+\.\d+\.\d+$/.test(v) && !newer(tag, v)));
  const missing = releases.filter(({ tag }) => !reached(tag)).sort((a, b) => a.published - b.published);
  const late = missing.find(({ published }) => now - published >= OVERDUE_HOURS * 3600_000);
  return { unlisted: late?.tag ?? "", settled: !missing.length };
}

/** `green` is the commits whose CI run on main passed. When there is nothing to release, `why` says what work that waited too long waits for. */
export function decide(git: Git, newest: string, main: string, green: Set<string>, now: number): Decision {
  const shipped = (since: string, until: string) => git("diff", "--name-only", since, until, "--", ...SHIPPED).trim() !== "";
  const commits = (until: string) => lines(git("rev-list", "--first-parent", `${newest}..${until}`));
  const reaches = (until: string) => commits(until).filter((sha) => shipped(`${sha}^`, sha));
  // A commit with nothing new for apps may still be the newest proof of one that has.
  const ready = commits(main).find((sha) => green.has(sha));
  const stray = lines(git("tag", "--list")).find((tag) => /^v\d+\.\d+\.\d+$/.test(tag) && newer(tag, newest));
  const nothing = { action: "none" as const, sha: "", tag: "", newest, notes: "" };
  if (!stray && ready && shipped(newest, ready)) {
    const titles = reaches(ready).map((sha) => git("show", "-s", "--format=%s", sha).trim());
    const version = nextVersion(newest, titles, git("diff", "--unified=0", newest, ready, "--", "src/*.cs"));
    return { action: "release", sha: ready, tag: `v${version}`, newest, notes: titles.map((title) => `- ${title}`).join("\n"), waiting: true, overdue: 0, why: "" };
  }
  const waiting = shipped(newest, main) ? reaches(main) : [];
  if (!waiting.length) return { ...nothing, waiting: false, overdue: 0, why: "" };
  const hours = Math.floor((now / 1000 - Number(git("show", "-s", "--format=%ct", waiting.at(-1)!))) / 3600);
  if (hours < OVERDUE_HOURS) return { ...nothing, waiting: true, overdue: 0, why: "" };
  const why = stray ? `the tag ${stray} has no release. Delete the tag` : "no commit with it has passed CI on main. A failure is a bug to fix";
  return { ...nothing, waiting: true, overdue: hours, why };
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  if (process.argv[2] !== "decide") throw new Error("Usage: node scripts/next-release.mts decide");
  const run = (command: string, args: string[]) => execFileSync(command, args, { encoding: "utf8", maxBuffer: 1 << 28 });
  const gh = (path: string, query: string) => run("gh", ["api", `repos/${process.env.GITHUB_REPOSITORY}/${path}`, "--jq", query]);
  const green = new Set(lines(gh("actions/workflows/ci.yml/runs?branch=main&event=push&status=success&per_page=100", ".workflow_runs[].head_sha")));
  const releases = lines(gh("releases?per_page=100", ".[] | select((.draft or .prerelease) | not) | [.tag_name, .published_at] | @tsv"))
    .map((line) => line.split("\t")).map(([tag, at]) => ({ tag, published: Date.parse(at) }));
  // A nuget.org that doesn't answer holds no release back: the next start asks again.
  const listed = await Promise.all(PACKAGES.map(async (id) => {
    const answer = await fetch(`https://api.nuget.org/v3-flatcontainer/${id}/index.json`, { signal: AbortSignal.timeout(30_000) });
    if (!answer.ok) throw new Error(`${id}: ${answer.status}`);
    return ((await answer.json()) as { versions: string[] }).versions;
  })).catch((error) => (console.error(`::warning::nuget.org didn't say what it lists: ${error}`), null));
  const next = decide((...args) => run("git", args), gh("releases/latest", ".tag_name").trim(), "origin/main", green, Date.now());
  const { unlisted, settled } = listing(releases, listed, Date.now());
  console.log(JSON.stringify({ ...next, unlisted, settled: settled && !next.waiting }));
}
