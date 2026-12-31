// Writes the files the README's "Use it" tells a newcomer to copy, so CI builds what the README says. A block names its file in its
// first line. The project settings go inside a project; the other blocks are whole files.
// Usage: node from-readme.mts <dir> <file>...   (writes only the files named, and fails when the README lacks one)
import { mkdir, readFile, writeFile } from "node:fs/promises";
import { join } from "node:path";

const [dir, ...wanted] = process.argv.slice(2);
if (!dir || !wanted.length) throw new Error("usage: node from-readme.mts <dir> <file>...");
const readme = (await readFile(new URL("../../README.md", import.meta.url), "utf8")).replaceAll("\r\n", "\n");
const blocks = new Map<string, string>();
for (const [, body] of readme.matchAll(/^```\w+\n([\s\S]*?)^```$/gm)) {
  const name = /^(?:\/\/ (\S+\.\w+)|<!-- (\S+\.\w+) -->)\n/.exec(body!);
  if (name) blocks.set((name[1] ?? name[2])!, body!);
}
await mkdir(dir, { recursive: true });
for (const file of wanted) {
  const body = blocks.get(file);
  if (!body) throw new Error(`README.md has no block that starts with ${file}. It has: ${[...blocks.keys()].join(", ")}`);
  await writeFile(join(dir, file), file.endsWith(".csproj") ? `<Project Sdk="Microsoft.NET.Sdk">\n${body}</Project>\n` : body);
}
console.log(`from-readme: ${wanted.join(", ")} in ${dir}`);
