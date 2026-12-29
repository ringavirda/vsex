// Prints the citation errors the design pages would have as public pages: run
// with `tsx src/citeReport.ts`, it reads every page of the design folder
// outside `deferred/` and counts what the stage passes still have to clear.
import { readFile } from "node:fs/promises";
import path from "node:path";
import { parse as parseYaml } from "yaml";
import { citationsOf, citationTable, type CitationFile, type CiteError } from "./citations.js";
import { markdownFiles } from "./design.js";
import { resolveLibrarySource, resolveSources, workspaceRoot } from "./sources.js";

const root = workspaceRoot();
const docsDir = resolveSources(root).find((source) => source.docsDir !== null)?.docsDir;
if (docsDir === null || docsDir === undefined) throw new Error("no source has a design folder");
const booksDir = resolveLibrarySource(root).booksDir;
const table = citationTable((parseYaml(await readFile(path.join(booksDir, "citations.yaml"), "utf8")) ?? {}) as CitationFile);

const found: { file: string; error: CiteError }[] = [];
for (const file of await markdownFiles(docsDir)) {
  if (file.startsWith("deferred/")) continue;
  const text = await readFile(path.join(docsDir, file), "utf8");
  for (const error of citationsOf(text, table, 0).errors) found.push({ file, error });
}

const count = (kind: CiteError["kind"]): number => found.filter((entry) => entry.error.kind === kind).length;
console.log(`unknown names: ${count("unknown")}`);
console.log(`ambiguous names: ${count("ambiguous")}`);
console.log(`tokens with no name: ${count("noname")}`);
console.log(`pages past the book: ${count("past")}`);
for (const { file, error } of found) console.log(`${file}:${error.line}: ${error.message}`);
