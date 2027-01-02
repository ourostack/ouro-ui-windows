// Which core release each vendored file is compared with. Most follow core-provenance.json's coreTag. A case file that
// code written here by hand must pass (OuroTurn.cs passes turn.cases.json) can carry a coreTag of its own, so it stays at
// the release the code passes while the rest moves on.

/** The case files that code written here must pass, so they can wait. core-cases.test.mts runs the others on core's own code, which moves with them.
 * The Item's spec waits too: its cases are in the spec itself, and nothing here is generated from it. Take it out once OuroItem passes the newest ones
 * (https://github.com/ourostack/ouro-ui/issues/7781 is about every other spec). The two pages' spec and the centred group's have the opposite reason: they are newer
 * than the rest, which don't have them yet. The page's is newer too, because OuroPage draws more of it than the rest's release has. Take two-pages out once coreTag is
 * v1.18.42 or later, and page and centered once it is v1.18.43 or later. */
export const WAITS = [...["accessible-names", "screens", "screens-page", "screens-fades", "screens-otp", "turn", "ideas", "action-reports"].map((name) => `vendor/core/${name}.cases.json`), ...["item", "page", "two-pages", "centered"].map((name) => `vendor/core/components/${name}.spec.json`)];

/** The release a recorded file comes from. */
export const tagOf = (recorded, here) => recorded.files[here]?.coreTag ?? recorded.coreTag;

/** The entry `update` records for a file: a file with its own tag keeps one. */
export const entryFor = (old, from, tag, sha256) => ({ from, ...(old?.coreTag ? { coreTag: tag } : {}), sha256 });

/** The case files `update --keep-cases` leaves where they are. */
export const keptFiles = (recorded) => WAITS.filter((here) => recorded.files[here]?.coreTag);

/** The update that repairs a wrong file without moving a case file that waits at another release. */
export const fixCommand = (recorded) =>
  `node scripts/provenance.mjs update ${recorded.coreTag}${WAITS.some((here) => recorded.files[here] && tagOf(recorded, here) !== recorded.coreTag) ? " --keep-cases" : ""}`;

/** What to do about a wrong file. `--keep-cases` leaves a case file with its own tag alone, so while one waits that file is put back by hand. */
export function fixFor(recorded, map, here) {
  const command = fixCommand(recorded);
  const own = keptFiles(recorded).includes(here) && recorded.files[here].coreTag;
  return own && command.endsWith("--keep-cases") ? `Fix: put back ${map[here]} and its hash from ouro-ui-core ${own}` : `Fix: ${command}`;
}

/** What is wrong with the case files `update --keep-cases` would leave where they are. The others may be wrong: the update repairs them.
 * `hashOf(here)` is the SHA-256 of the file here, or undefined when it's missing. */
export async function keptProblems(recorded, map, hashOf, manifest) {
  const problems = WAITS.filter((here) => map[here] && !recorded.files[here])
    .map((here) => `${here}: not recorded, so its release isn't known. Fix: record the release it came from, or run the update without --keep-cases to move every case file`);
  const files = Object.fromEntries(keptFiles(recorded).map((here) => [here, recorded.files[here]]));
  problems.push(...ownTagProblems({ ...recorded, files }, map));
  for (const [here, { from, sha256, coreTag }] of Object.entries(files)) {
    const got = hashOf(here);
    if (from !== map[here]) problems.push(`${here}: recorded from ${from}, and comes from ${map[here]}. ${fixFor(recorded, map, here)}`);
    else if (!got) problems.push(`${here}: missing. ${fixFor(recorded, map, here)}`);
    else if (got !== sha256) problems.push(`${here}: differs from ${coreTag}'s ${from}. Vendored files are never edited. Fix: change core, release it, then update.`);
  }
  return problems.length ? problems : releaseProblems({ ...recorded, files }, manifest, map);
}

/** Own tags that can't be used: core's code and its other specs move together, so only the files in WAITS can wait, at a release. */
export function ownTagProblems(recorded, map) {
  return Object.entries(recorded.files).filter(([, { coreTag }]) => coreTag !== undefined).flatMap(([here, { coreTag }]) =>
    !WAITS.includes(here) || !map[here] ? [`${here}: has a coreTag of its own, and only ${WAITS.join(", ")} can. Fix: remove it, then ${fixCommand(recorded)}`]
    : !/^v\d+\.\d+\.\d+$/.test(coreTag) ? [`${here}: its coreTag is ${JSON.stringify(coreTag)}, not a release such as ${recorded.coreTag}. Fix: name the release the file came from.`]
    : []);
}

/** Every dist file whose recorded hash isn't the one in the release it names. `manifest(tag)` is that release's
 * dist-manifest.json's files, read once per release. */
export async function releaseProblems(recorded, manifest, map) {
  const problems = [];
  const dist = Object.entries(recorded.files).filter(([, { source }]) => source !== "tag");
  for (const [tag, files] of Map.groupBy(dist, ([here]) => tagOf(recorded, here))) {
    try {
      const shipped = await manifest(tag);
      for (const [here, { from, sha256 }] of files) if (shipped[from] !== sha256) problems.push(`${here}: recorded hash isn't ${tag}'s ${from}. ${fixFor(recorded, map, here)}`);
    } catch (error) { problems.push(error.message); }
  }
  return problems;
}
