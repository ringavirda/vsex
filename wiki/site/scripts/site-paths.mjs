// Rewrites the render and schematic records of a built site from paths on the build machine to paths on
// the site, and fails when any text file of the site still names a home directory: the build machine's,
// or any `/home/<name>/`.
//
// Usage: node scripts/site-paths.mjs [dist directory, default apps/site/dist]
import { readFileSync, readdirSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { extname, join, resolve } from "node:path";

const TEXT = new Set([".html", ".js", ".mjs", ".css", ".json", ".svg", ".txt", ".xml", ".map"]);
const dist = resolve(process.argv[2] ?? "apps/site/dist");
const home = `${homedir()}/`;
const HOME = new RegExp(`/home/[A-Za-z0-9_.-]+/|${home}`);

/** A string of a record with the build machine's part of each path removed. */
function sitePath(text) {
  return text
    .replaceAll(/\/[^\s"']*\/apps\/site\/public\//g, "/")
    .replaceAll(new RegExp(`${home}[^\\s"']*/`, "g"), "");
}

let rewritten = 0;
const left = [];
for (const entry of readdirSync(dist, { recursive: true, withFileTypes: true })) {
  if (!entry.isFile() || !TEXT.has(extname(entry.name))) continue;
  const file = join(entry.parentPath, entry.name);
  const text = readFileSync(file, "utf8");
  if (!HOME.test(text)) continue;
  if (extname(file) !== ".json") {
    left.push(file);
    continue;
  }
  const clean = JSON.stringify(
    JSON.parse(text, (_, value) => (typeof value === "string" ? sitePath(value) : value))
  );
  if (HOME.test(clean)) left.push(file);
  writeFileSync(file, clean);
  rewritten += 1;
}
console.log(`site paths: ${rewritten} record(s) rewritten`);
if (left.length > 0) {
  console.error(`site paths: still naming a home directory:\n${left.join("\n")}`);
  process.exit(1);
}
