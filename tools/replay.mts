// Core's behaviour cases on Windows: compares what tools/walk saw after each input (replay.json) with what the case says must follow, with core's own comparison,
// and prints core's line for each, which web's cross-kit grid reads from the `windows` job's log (ourostack/ouro-ui scripts/cross-kit/table.mjs).
// Usage: node tools/replay.mts <evidence dir>. Exit 1 when any case fails or wasn't replayed.
import { readFile, readdir, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { replayLine, replayProblems, type BehaviourCase, type StepObservation } from "../vendor/core/ouro-replay.mts";

const [dir] = process.argv.slice(2);
if (!dir) {
  process.stderr.write("usage: node tools/replay.mts <evidence dir>\n");
  process.exit(2);
}
const json = async (path: string) => JSON.parse((await readFile(path, "utf8")).replace(/^\uFEFF/, ""));
const specs = fileURLToPath(new URL("../vendor/core/components/", import.meta.url));
const seen = (await json(join(dir, "replay.json"))) as { spec: string; id: string; observed: StepObservation[]; stopped: string | null }[];

const lines: string[] = [];
const all: string[] = [];
for (const file of (await readdir(specs)).filter((f) => f.endsWith(".spec.json")).sort()) {
  const spec = (await json(join(specs, file))) as { name: string; behaviour?: BehaviourCase[] };
  for (const c of spec.behaviour ?? []) {
    const got = seen.find((s) => s.spec === spec.name && s.id === c.id);
    const problems = got?.stopped ? [`The replay stopped at step ${got.observed.length + 1}: ${got.stopped}`] : replayProblems(c, got?.observed ?? []);
    lines.push(replayLine(spec.name, c.id, problems));
    all.push(...problems.map((p) => `- ${spec.name}/${c.id}: ${p}`));
  }
}
for (const line of lines) console.log(line);
const passed = lines.filter((l) => l.endsWith(": pass")).length;
await writeFile(join(dir, "replay.md"), [`## Core's behaviour cases: ${passed} of ${lines.length} pass`, "", ...all, ""].join("\n"));
if (all.length) console.log(`\n${all.join("\n")}`);
process.exitCode = lines.length > 0 && passed === lines.length ? 0 : 1;
