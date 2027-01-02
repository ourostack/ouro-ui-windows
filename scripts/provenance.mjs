// What comes from ouro-ui-core is vendored from a release, by SHA-256, and never edited (AGENTS.md).
// core-provenance.json names the core tag and, for each file here, the path it came from and its hash. Most come from
// the release's dist/; the composed tree's conformance cases live only in core's source tree, so they come from the
// tag itself (`"source": "tag"`). A case file, or the Item's spec, with a coreTag of its own is at that release instead, the
// newest one the C# here passes.
//
//   node scripts/provenance.mjs check            every vendored file matches its recorded hash, every recorded hash
//                                                matches the release's dist-manifest.json or the file at the tag, and
//                                                every case at the tag is vendored (all fetched from GitHub)
//   node scripts/provenance.mjs update vX.Y.Z    take every file from that core release and tag, and record it
//       --keep-cases                             leave the case files that have a coreTag of their own where they are
//
// update downloads with `gh`; check needs only the network (and uses GH_TOKEN, when set, to list the cases).
import { createHash } from "node:crypto";
import { execFileSync } from "node:child_process";
import { mkdtempSync, readFileSync, writeFileSync, mkdirSync, copyFileSync, readdirSync, rmSync, existsSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { entryFor, fixFor, keptFiles, keptProblems, ownTagProblems, releaseProblems, tagOf } from "./provenance-release.mjs";

const root = new URL("..", import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, "$1");
const file = join(root, "core-provenance.json");
const sha = (bytes) => createHash("sha256").update(bytes).digest("hex");
const [cmd, tag, ...flags] = process.argv.slice(2);
const keepCases = flags.includes("--keep-cases");
const known = flags.every((flag) => flag === "--keep-cases");

/** Where each file here comes from in a core release's dist/. */
const MAP = {
  "vendor/core/ouro-actions.mts": "dist/actions/ouro-actions.mts",
  "vendor/core/ouro-actions-windows.mts": "dist/actions/ouro-actions-windows.mts",
  "vendor/core/components.claims.json": "dist/hx/components.claims.json",
  "vendor/core/ouro-same-tree.mts": "dist/hx/ouro-same-tree.mts",
  "vendor/core/same-tree.cases.json": "dist/hx/same-tree.cases.json",
  "vendor/core/ouro-replay.mts": "dist/hx/ouro-replay.mts",
  "vendor/core/replay.cases.json": "dist/hx/replay.cases.json",
  "vendor/core/ouro-same-screen.mts": "dist/hx/ouro-same-screen.mts",
  "vendor/core/same-screen.cases.json": "dist/hx/same-screen.cases.json",
  "vendor/core/journeys/list.journey.json": "dist/hx/journeys/list.journey.json",
  "vendor/core/journeys/list.web.json": "dist/hx/journeys/list.web.json",
  "vendor/core/ouro-accessible-name.mts": "dist/hx/ouro-accessible-name.mts",
  "vendor/core/accessible-names.cases.json": "dist/hx/accessible-names.cases.json",
  "vendor/core/ouro-turn.mts": "dist/hx/ouro-turn.mts",
  "vendor/core/turn.cases.json": "dist/hx/turn.cases.json",
  "vendor/core/ideas.cases.json": "dist/hx/ideas.cases.json",
  "vendor/core/action-reports.cases.json": "dist/hx/action-reports.cases.json",
  "vendor/core/components/component.schema.json": "dist/hx/components/component.schema.json",
  "vendor/core/components/button.spec.json": "dist/hx/components/button.spec.json",
  "vendor/core/components/badge.spec.json": "dist/hx/components/badge.spec.json",
  "vendor/core/components/card.spec.json": "dist/hx/components/card.spec.json",
  "vendor/core/components/page-header.spec.json": "dist/hx/components/page-header.spec.json",
  "vendor/core/components/page.spec.json": "dist/hx/components/page.spec.json",
  "vendor/core/components/two-pages.spec.json": "dist/hx/components/two-pages.spec.json",
  "vendor/core/components/centered.spec.json": "dist/hx/components/centered.spec.json",
  "vendor/core/components/item.spec.json": "dist/hx/components/item.spec.json",
  "vendor/core/components/checkbox.spec.json": "dist/hx/components/checkbox.spec.json",
  "vendor/core/components/text-field.spec.json": "dist/hx/components/text-field.spec.json",
  "vendor/core/components/otp-field.spec.json": "dist/hx/components/otp-field.spec.json",
  "vendor/core/components/separator.spec.json": "dist/hx/components/separator.spec.json",
  "vendor/core/components/description-list.spec.json": "dist/hx/components/description-list.spec.json",
  "vendor/core/components/tabs.spec.json": "dist/hx/components/tabs.spec.json",
  "vendor/core/components/tab-bar.spec.json": "dist/hx/components/tab-bar.spec.json",
  "vendor/core/components/sidebar.spec.json": "dist/hx/components/sidebar.spec.json",
  "vendor/core/components/dialog.spec.json": "dist/hx/components/dialog.spec.json",
  "vendor/core/components/sheet.spec.json": "dist/hx/components/sheet.spec.json",
  "vendor/core/components/confirm-dialog.spec.json": "dist/hx/components/confirm-dialog.spec.json",
  "vendor/core/components/item-group.spec.json": "dist/hx/components/item-group.spec.json",
  "vendor/core/components/swipe-actions.spec.json": "dist/hx/components/swipe-actions.spec.json",
  "vendor/core/components/reorderable.spec.json": "dist/hx/components/reorderable.spec.json",
  "vendor/core/components/conversation-list.spec.json": "dist/hx/components/conversation-list.spec.json",
  "vendor/core/components/message.spec.json": "dist/hx/components/message.spec.json",
  "vendor/core/components/reaction-bar.spec.json": "dist/hx/components/reaction-bar.spec.json",
  "vendor/core/components/message-list.spec.json": "dist/hx/components/message-list.spec.json",
  "vendor/core/components/composer.spec.json": "dist/hx/components/composer.spec.json",
  "vendor/core/components/table.spec.json": "dist/hx/components/table.spec.json",
  "vendor/core/components/select.spec.json": "dist/hx/components/select.spec.json",
  "vendor/core/components/switch.spec.json": "dist/hx/components/switch.spec.json",
  "vendor/core/components/field.spec.json": "dist/hx/components/field.spec.json",
  "vendor/core/components/update-surface.spec.json": "dist/hx/components/update-surface.spec.json",
  "vendor/core/ouro-composed.mts": "dist/composed/ouro-composed.mts",
  "vendor/core/ouro-mcp-app.mts": "dist/composed/ouro-mcp-app.mts",
  "vendor/core/ouro-screen.mts": "dist/composed/ouro-screen.mts",
  "vendor/core/screens.cases.json": "dist/hx/screens.cases.json",
  "vendor/core/screens-page.cases.json": "dist/hx/screens.cases.json",
  "vendor/core/screens-fades.cases.json": "dist/hx/screens.cases.json",
  "vendor/core/screens-otp.cases.json": "dist/hx/screens.cases.json",
  "vendor/core/ouro-a2ui.mts": "dist/a2ui/ouro-a2ui.mts",
  "vendor/core/ouro-a2ui-catalog.mts": "dist/a2ui/ouro-a2ui-catalog.mts",
  "vendor/core/a2ui/catalog.json": "dist/hx/a2ui/catalog.json",
  "src/Ouro.UI.Windows/Vendor/OuroTokens.cs": "dist/windows/OuroTokens.cs",
  "src/Ouro.UI.Windows/Vendor/OuroTokens.xaml": "dist/windows/OuroTokens.xaml",
};

/** Files core keeps in its source tree and no release's dist/: taken from the tag. */
const TREE = {
  "vendor/core/a2ui/conformance/recipe.catalog.json": "standard/hx/a2ui/conformance/recipe.catalog.json",
};
/** Folders of them, every .json file in each: the trees every renderer of the composed tree must draw, and the updates it must apply. */
const TREE_DIRS = {
  "vendor/core/a2ui/conformance/cases": "standard/hx/a2ui/conformance/cases",
  "vendor/core/composed/updates": "standard/hx/composed/updates",
};
const REPO = "ourostack/ouro-ui-core";
const gh = (args) => execFileSync("gh", args, { maxBuffer: 64 * 1024 * 1024 });
const WAITS = [1000, 4000, 10000];
/** Fetches a URL, trying again when GitHub is briefly unavailable (429, 5xx or a dropped connection). Any other answer, such as 404, comes back at once. */
const get = async (url, options) => {
  for (let tries = 0; ; tries++) {
    const response = await fetch(url, options).catch((error) => ({ ok: false, status: error.cause?.code ?? error.message, dropped: true }));
    response.unavailable = !!response.dropped || response.status === 429 || response.status >= 500;
    if (!response.unavailable || tries === WAITS.length) return response;
    await new Promise((resolve) => setTimeout(resolve, WAITS[tries]));
  }
};
/** What to do about a download that failed: `missing` when GitHub answered that it isn't there. */
const fix = (response, missing) => (response.unavailable ? "GitHub is unavailable. Fix: run this check again later" : `Fix: ${missing}`);
/** The .json files in a vendored folder here. */
const onDisk = (here) => (existsSync(join(root, here)) ? readdirSync(join(root, here)).filter((n) => n.endsWith(".json")).sort() : []);
/** Every file in core's tree at a tag, by path, with git's hash of its bytes. One request, as GitHub's raw file server answers 503 too often for a download per file. */
const treeAt = async (tag) => {
  const token = process.env.GH_TOKEN ?? process.env.GITHUB_TOKEN;
  const url = `https://api.github.com/repos/${REPO}/git/trees/${tag}?recursive=1`;
  const response = await get(url, { headers: { accept: "application/vnd.github+json", ...(token ? { authorization: `Bearer ${token}` } : {}) } });
  if (!response.ok) throw new Error(`${url}: ${response.status}. ${fix(response, `is ${tag} a tag of ${REPO}? Without GH_TOKEN, GitHub also refuses after 60 requests an hour`)}`);
  const { tree, truncated } = await response.json();
  if (truncated) throw new Error(`${url}: GitHub left files out of its answer. Fix: list each folder on its own`);
  return new Map(tree.filter((e) => e.type === "blob").map((e) => [e.path, e.sha]));
};
/** The .json files directly in a folder of that tree, by name. */
const listed = (tree, dir) => [...tree.keys()].filter((path) => dirname(path) === dir && path.endsWith(".json")).map((path) => path.slice(dir.length + 1)).sort();
/** The hash git gives a file with these bytes. */
const gitSha = (bytes) => createHash("sha1").update(`blob ${bytes.length}\0`).update(bytes).digest("hex");

/** The files of a release's dist-manifest.json, with their hashes. */
const manifest = async (t) => {
  const url = `https://github.com/${REPO}/releases/download/${t}/dist-manifest.json`;
  const response = await get(url);
  if (!response.ok) throw new Error(`${url}: ${response.status}. ${fix(response, `is ${t} released?`)}`);
  return (await response.json()).files;
};

if (cmd === "update" && /^v\d+\.\d+\.\d+$/.test(tag ?? "") && known) {
  const recorded = JSON.parse(readFileSync(file, "utf8"));
  const old = recorded.files;
  const kept = keepCases ? keptFiles(recorded) : [];
  if (keepCases) {
    // Before anything is written: a new record must never bless a case file that was edited here.
    const hashOf = (here) => (existsSync(join(root, here)) ? sha(readFileSync(join(root, here))) : undefined);
    const problems = await keptProblems(recorded, MAP, hashOf, manifest);
    for (const p of problems) console.error(`provenance: ${p}`);
    if (problems.length) process.exit(1);
  }
  const dir = mkdtempSync(join(tmpdir(), "ouro-core-"));
  execFileSync("gh", ["release", "download", tag, "-R", "ourostack/ouro-ui-core", "-p", `ouro-ui-core-${tag}-dist.zip`, "-D", dir], { stdio: "inherit" });
  mkdirSync(join(dir, "dist"));
  execFileSync("tar", ["-xf", join(dir, `ouro-ui-core-${tag}-dist.zip`), "-C", join(dir, "dist")], { stdio: "inherit" });
  const files = {};
  for (const [here, from] of Object.entries(MAP)) {
    if (kept.includes(here)) { files[here] = old[here]; continue; }
    mkdirSync(dirname(join(root, here)), { recursive: true });
    copyFileSync(join(dir, from), join(root, here));
    files[here] = entryFor(old[here], from, tag, sha(readFileSync(join(root, here))));
  }
  const tree = { ...TREE };
  const core = await treeAt(tag);
  for (const [here, from] of Object.entries(TREE_DIRS)) {
    // A case core dropped or renamed goes too: the folder holds exactly the tag's cases.
    for (const name of onDisk(here)) rmSync(join(root, here, name));
    for (const name of listed(core, from)) tree[`${here}/${name}`] = `${from}/${name}`;
  }
  for (const [here, from] of Object.entries(tree)) {
    mkdirSync(dirname(join(root, here)), { recursive: true });
    writeFileSync(join(root, here), gh(["api", "-H", "Accept: application/vnd.github.raw", `repos/${REPO}/contents/${from}?ref=${tag}`]));
    files[here] = { from, source: "tag", sha256: sha(readFileSync(join(root, here))) };
  }
  writeFileSync(file, `${JSON.stringify({ coreTag: tag, files }, null, 2)}\n`);
  for (const here of kept) console.log(`provenance: kept ${here} at ${old[here].coreTag}; move it once the C# passes its cases.`);
  console.log(`provenance: vendored ${Object.keys(files).length - kept.length} files from ouro-ui-core ${tag}. Run the generators (README) and commit.`);
} else if (cmd === "check") {
  const recorded = JSON.parse(readFileSync(file, "utf8"));
  const problems = [];
  // Where each file must come from: a release's dist/, or the tag's tree. A record can't move a file to another path or source.
  const expected = Object.fromEntries([...Object.entries(MAP).map(([h, from]) => [h, { from }]), ...Object.entries(TREE).map(([h, from]) => [h, { from, source: "tag" }])]);
  problems.push(...ownTagProblems(recorded, MAP));
  // Without the tree nothing below can be judged, so stop there.
  const core = await treeAt(recorded.coreTag).catch((e) => { console.error(`provenance: ${e.message}`); process.exit(1); });
  for (const [here, from] of Object.entries(TREE_DIRS)) {
    for (const name of listed(core, from)) expected[`${here}/${name}`] = { from: `${from}/${name}`, source: "tag" };
    for (const name of onDisk(here)) if (!recorded.files[`${here}/${name}`]) problems.push(`${here}/${name}: not from core. Fix: delete it; vendored folders hold only core's files.`);
  }
  for (const [here, want] of Object.entries(expected)) {
    const got = recorded.files[here];
    if (!got) problems.push(`${here}: not recorded. ${fixFor(recorded, MAP, here)}`);
    else if (got.from !== want.from || got.source !== want.source) problems.push(`${here}: recorded as ${got.source ?? "dist"} ${got.from}, and comes from ${want.source ?? "dist"} ${want.from}. ${fixFor(recorded, MAP, here)}`);
  }
  for (const here of Object.keys(recorded.files)) if (!expected[here]) problems.push(`${here}: recorded, and nothing here comes from it. ${fixFor(recorded, MAP, here)}`);
  for (const [here, { from, sha256, source }] of Object.entries(recorded.files)) {
    let bytes;
    try { bytes = readFileSync(join(root, here)); } catch { problems.push(`${here}: missing. ${fixFor(recorded, MAP, here)}`); continue; }
    if (sha(bytes) !== sha256) problems.push(`${here}: differs from ${tagOf(recorded, here)}'s ${from}. Vendored files are never edited. Fix: change core, release it, then update.`);
    // The file matches its record, so git's hash of it shows whether the record matches the tag.
    else if (source === "tag" && gitSha(bytes) !== core.get(from)) problems.push(`${here}: recorded hash isn't ${from} at ${recorded.coreTag}. ${fixFor(recorded, MAP, here)}`);
  }
  if (!problems.length) problems.push(...await releaseProblems(recorded, manifest, MAP));
  for (const p of problems) console.error(`provenance: ${p}`);
  if (problems.length) process.exit(1);
  const held = Object.keys(recorded.files).filter((here) => tagOf(recorded, here) !== recorded.coreTag);
  console.log(`provenance: ${Object.keys(recorded.files).length - held.length} files match ouro-ui-core ${recorded.coreTag}.`);
  for (const here of held) console.log(`provenance: ${here} matches ${tagOf(recorded, here)}, and waits for the code here to pass ${recorded.coreTag}'s.`);
} else {
  console.error("usage: node scripts/provenance.mjs check | update vX.Y.Z [--keep-cases]");
  process.exit(2);
}
