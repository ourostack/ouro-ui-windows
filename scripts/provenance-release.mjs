// Which core release each vendored file is compared with. Most follow core-provenance.json's coreTag. A case file that
// code written here by hand must pass (OuroTurn.cs passes turn.cases.json) can carry a coreTag of its own, so it stays at
// the release the code passes while the rest moves on.

/** The case files that code written here must pass, so they can wait. core-cases.test.mts runs the others on core's own code, which moves with them. */
export const WAITS = ["accessible-names", "screens", "turn"].map((name) => `vendor/core/${name}.cases.json`);

/** The release a recorded file comes from. */
export const tagOf = (recorded, here) => recorded.files[here]?.coreTag ?? recorded.coreTag;

/** The entry `update` records for a file: a file with its own tag keeps one. */
export const entryFor = (old, from, tag, sha256) => ({ from, ...(old?.coreTag ? { coreTag: tag } : {}), sha256 });

/** Own tags that can't be used: core's code and specs move together, so only the files in WAITS can wait, at a release. */
export function ownTagProblems(recorded, map) {
  return Object.entries(recorded.files).filter(([, { coreTag }]) => coreTag !== undefined).flatMap(([here, { coreTag }]) =>
    !WAITS.includes(here) || !map[here] ? [`${here}: has a coreTag of its own, and only ${WAITS.join(", ")} can. Fix: remove it, then node scripts/provenance.mjs update ${recorded.coreTag}`]
    : !/^v\d+\.\d+\.\d+$/.test(coreTag) ? [`${here}: its coreTag is ${JSON.stringify(coreTag)}, not a release such as ${recorded.coreTag}. Fix: name the release the file came from.`]
    : []);
}

/** Every dist file whose recorded hash isn't the one in the release it names. `manifest(tag)` is that release's
 * dist-manifest.json's files, read once per release. */
export async function releaseProblems(recorded, manifest) {
  const problems = [];
  const dist = Object.entries(recorded.files).filter(([, { source }]) => source !== "tag");
  for (const [tag, files] of Map.groupBy(dist, ([here]) => tagOf(recorded, here))) {
    try {
      const shipped = await manifest(tag);
      for (const [here, { from, sha256 }] of files) if (shipped[from] !== sha256) problems.push(`${here}: recorded hash isn't ${tag}'s ${from}. Fix: ${tag === recorded.coreTag ? "" : `record ${tag}'s file and hash, or take the newest with `}node scripts/provenance.mjs update ${recorded.coreTag}`);
    } catch (error) { problems.push(error.message); }
  }
  return problems;
}
