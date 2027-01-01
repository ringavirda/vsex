import { describe, expect, it, beforeEach, afterEach } from "vitest";
import { existsSync } from "node:fs";
import { cp, mkdtemp, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { build, type SectionIndex } from "../src/build.js";
import { readBuilt } from "./builtIndex.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const sectionWorkspace = path.resolve(here, "fixtures/section-workspace");

let outDir: string;
let brandDir: string;
let workspace: string;

beforeEach(async () => {
  outDir = await mkdtemp(path.join(os.tmpdir(), "exwiki-content-"));
  brandDir = await mkdtemp(path.join(os.tmpdir(), "exwiki-brand-"));
  workspace = await mkdtemp(path.join(os.tmpdir(), "exwiki-sections-"));
  await cp(sectionWorkspace, workspace, { recursive: true });
});

afterEach(async () => {
  for (const dir of [outDir, brandDir, workspace]) await rm(dir, { recursive: true, force: true });
});

async function readSection(section: string): Promise<SectionIndex> {
  return (await readBuilt(path.join(outDir, section, "section.json"))) as SectionIndex;
}

describe("section pages", () => {
  // Fails with the Home skip in planSectionPages removed (Home joins the pages).
  it("writes a section's top-level pages to section.json, not Home or an underscore file", async () => {
    const result = await build({ workspace, outDir, brandDir });

    expect(result.errors).toEqual([]);
    expect(result.written).toContain(path.join(outDir, "current", "section.json"));
    const current = await readSection("current");
    expect(current.section).toBe("current");
    expect(current.pages.map((page) => [page.slug, page.title, page.kind, page.source])).toEqual([
      ["Notes", "Release notes", "wiki", "wiki/pages/current/Notes.md"],
      ["Other", "Other", "wiki", "wiki/pages/current/Other.md"]
    ]);
    expect(current.pages[0]?.headings.map((heading) => heading.id)).toEqual(["older"]);
    expect(existsSync(path.join(outDir, "modders", "section.json"))).toBe(false);
  });

  // Fails with hrefFor's empty-key branch removed (the sibling link becomes
  // /current//Other/), and with the routes check in wikiLinks removed (the
  // broken links stay and warn of nothing).
  it("links a sibling by slug and checks root-relative links against the run's pages and headings", async () => {
    const result = await build({ workspace, outDir, brandDir });
    const html = (await readSection("current")).pages[0]?.html ?? "";

    expect(html).toContain('href="/current/ppex/FAQ/#open-ends"');
    expect(html).toContain('href="/current/ppex/"');
    expect(html.match(/href="\/current\/Other\/"/g)).toHaveLength(2);
    expect(html).not.toContain("/current/ppex/Nope/");
    expect(html).toContain("a missing page");
    expect(html).not.toContain("#nope");
    expect(html).toContain("a missing heading");
    expect(result.warnings).toContain('broken wiki link to "/current/ppex/Nope/" in current (on "Release notes")');
    expect(result.warnings).toContain('broken wiki link to "/current/ppex/FAQ/#nope" in current (on "Release notes")');
  });

  // Fails with the key-slug check in planSectionPages removed (no error, and
  // the page is written).
  it("refuses a section page whose slug is a key of the section", async () => {
    await writeFile(path.join(workspace, "wiki/pages/current/ppex.md"), "# Clash\n");

    const result = await build({ workspace, outDir, brandDir });

    expect(result.errors).toEqual([
      "section page current/ppex takes the slug of a key: wiki/pages/current/ppex.md"
    ]);
    expect((await readSection("current")).pages.map((page) => page.slug)).toEqual(["Notes", "Other"]);
  });
});
