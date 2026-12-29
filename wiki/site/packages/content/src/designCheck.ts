// Prints what stops the named design pages from going public: run with
// `tsx src/designCheck.ts machines/coke-oven.md ...`, paths below the design
// folder; with no paths it reads every page already public. Exits 1 on any
// finding, 0 when none.
import { existsSync } from "node:fs";
import { readFile } from "node:fs/promises";
import path from "node:path";
import { parse as parseYaml } from "yaml";
import { citationsOf, citationTable, type CitationFile } from "./citations.js";
import { designCiteText, markdownFiles, PERIOD_BASIS, readDesign } from "./design.js";
import { gateText } from "./library.js";
import { resolveLibrarySource, resolveSources, workspaceRoot } from "./sources.js";

const FRONTMATTER = /^---\r?\n([\s\S]*?)\r?\n---\r?\n?/;
const IMAGE = /!\[[^\]]*\]\((images\/[^)\s]+)\)/g;

const root = workspaceRoot();
const docsDir = resolveSources(root).find((source) => source.docsDir !== null)?.docsDir;
if (docsDir === null || docsDir === undefined) throw new Error("no source has a design folder");
const booksDir = resolveLibrarySource(root).booksDir;
const table = citationTable((parseYaml(await readFile(path.join(booksDir, "citations.yaml"), "utf8")) ?? {}) as CitationFile);

async function front(file: string): Promise<Record<string, unknown>> {
  const match = FRONTMATTER.exec(await readFile(path.join(docsDir as string, file), "utf8"));
  return match?.[1] === undefined ? {} : ((parseYaml(match[1]) ?? {}) as Record<string, unknown>);
}

const keys = new Set(resolveSources(root).filter((source) => source.docsDir !== null).map((source) => source.key));
const readErrors: string[] = [];
const designPages = await readDesign(docsDir, keys, readErrors);

const named = process.argv.slice(2);
const files: string[] = [...named];
if (named.length === 0) {
  for (const file of await markdownFiles(docsDir)) {
    if (!file.startsWith("deferred/") && (await front(file))["public"] === true) files.push(file);
  }
}

let findings = 0;
const report = (file: string, line: number, message: string): void => {
  findings++;
  console.log(`${file}:${line}: ${message}`);
};
for (const error of readErrors) {
  const found = /^design\/(.*?\.md): (.*)$/.exec(error);
  if (found?.[1] !== undefined && files.includes(found[1]) && /^(lead|plate|compare|a page with compare)/.test(found[2] ?? "")) report(found[1], 1, found[2] ?? "");
}
for (const file of files) {
  const raw = await readFile(path.join(docsDir, file), "utf8");
  const match = FRONTMATTER.exec(raw);
  const data = await front(file);
  if (data["public"] !== true) report(file, 1, "no public: true on line 1's frontmatter");
  if (!Array.isArray(data["mods"]) || data["mods"].length === 0) report(file, 1, "no mods list");
  const body = match === null ? raw : raw.slice(match[0].length);
  const skipped = match === null ? 0 : match[0].split("\n").length - 1;
  for (const { line, term } of gateText(body, [])) report(file, skipped + line, `holds ${term}`);
  for (const error of citationsOf(body, table, skipped).errors) report(file, error.line, error.message);
  const built = designPages.find((page) => `${page.path}.md` === file);
  if (built !== undefined) {
    for (const error of citationsOf(designCiteText(built), table, 0).errors) report(file, 1, `lead, plate or compare: ${error.message}`);
    for (const mod of built.mods) {
      if (built.plate !== undefined && !existsSync(path.join(docsDir, "..", "..", mod, built.plate.image))) {
        report(file, 1, `${built.plate.image} is not in ${mod}`);
      }
    }
  }
  if (file.startsWith("explained/") && (typeof data["stage"] !== "string" || typeof data["order"] !== "number")) {
    report(file, 1, "no stage and order for the sidebar");
  }
  if (!file.startsWith("foundations/") && data["compare"] === undefined && !PERIOD_BASIS.test(body)) {
    report(file, 1, "no Period basis section");
  }
  body.split("\n").forEach((line, at) => {
    if (/\bper cent\b/i.test(line.replace(/"[^"]*"/g, ""))) report(file, skipped + at + 1, "per cent outside a quotation");
  });
  const images = [...body.matchAll(IMAGE)].map((found) => found[1] as string);
  if (images.length > 0 && !/^## Picture credits$/m.test(body)) report(file, 1, "images and no Picture credits section");
  const mods = Array.isArray(data["mods"]) ? (data["mods"] as string[]) : [];
  for (const image of images) {
    for (const mod of mods) {
      if (!existsSync(path.join(docsDir, "..", "..", mod, image))) report(file, 1, `${image} is not in ${mod}`);
    }
  }
}
console.log(`${files.length} pages, ${findings} findings`);
process.exitCode = findings === 0 ? 0 : 1;
