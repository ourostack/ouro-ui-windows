// Holds Windows' reading of core's list journey to the one accepted before it (tools/journey/list.windows.json), with core's own comparison and no allowances.
// The comparison with web can't do this: where Windows differs from web on purpose, core's journey allows any value there, so a row 1 epx high or a list item
// with the wrong name would pass it.
// Usage: node tools/journey.mts <list.windows.json>. Exit 1 on any difference.
import { readFile } from "node:fs/promises";
import { compareScreens, describeDifference, type ScreenReading } from "../vendor/core/ouro-same-screen.mts";

const accepted = "tools/journey/list.windows.json";
const json = async (path: string | URL): Promise<ScreenReading> => JSON.parse((await readFile(path, "utf8")).replace(/^\uFEFF/, ""));

export const acceptedReading = () => json(new URL("journey/list.windows.json", import.meta.url));

/** What a new reading changes from the accepted one, a line each. */
export const changes = (before: ScreenReading, now: ScreenReading): string[] =>
  compareScreens(before.steps, now.steps).differences.map((d) => describeDifference(d, before, now));

if (import.meta.main) {
  const [file] = process.argv.slice(2);
  if (!file) {
    process.stderr.write("usage: node tools/journey.mts <list.windows.json>\n");
    process.exit(2);
  }
  const found = changes(await acceptedReading(), await json(file));
  for (const line of found) console.log(line);
  console.log(`The list journey on Windows, against its accepted reading: ${found.length} differences.`);
  if (found.length) console.log(`"web" in the lines above is the accepted reading. Fix: undo what moved or renamed these. If the change is meant, replace ${accepted} with list.windows.json from this run's windows-evidence artifact.`);
  process.exitCode = found.length ? 1 : 0;
}
