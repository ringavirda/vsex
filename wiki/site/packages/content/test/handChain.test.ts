import { readdirSync, readFileSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";

const wiki = new URL("../../../../pages/iiex/", import.meta.url).pathname;

function sources(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap((entry) =>
    entry.isDirectory()
      ? sources(path.join(dir, entry.name))
      : entry.name.endsWith(".md") && !entry.name.startsWith("_")
        ? [path.join(dir, entry.name)]
        : []
  );
}

describe("hand-written text", () => {
  // Fails if a source brings back a numbered "Crafting chain" list the graph and the step panels already replace.
  it("holds no crafting chain section", () => {
    const found = sources(wiki).filter((file) => /^#{1,3} +crafting chain\s*$/im.test(readFileSync(file, "utf8")));
    expect(found.map((file) => path.relative(wiki, file))).toEqual([]);
  });
});
