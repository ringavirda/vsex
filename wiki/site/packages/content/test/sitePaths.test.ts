import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { spawnSync } from "node:child_process";
import { mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";

const script = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../../../scripts/site-paths.mjs");
const home = os.homedir();

let dist: string;

beforeEach(async () => {
  dist = await mkdtemp(path.join(os.tmpdir(), "exwiki-site-paths-"));
});

afterEach(async () => {
  await rm(dist, { recursive: true, force: true });
});

async function plant(file: string, text: string): Promise<void> {
  await mkdir(path.dirname(path.join(dist, file)), { recursive: true });
  await writeFile(path.join(dist, file), text);
}

function run(): { status: number | null; stderr: string } {
  return spawnSync(process.execPath, [script, dist], { encoding: "utf8" });
}

describe("site-paths", () => {
  it("turns the build machine's paths in a record into site paths", async () => {
    await plant(
      "renders/a/a.json",
      JSON.stringify({ files: [`${home}/w/apps/site/public/renders/a/a-iso.png`], warnings: [`${home}/w/shapes/a.json`] })
    );

    expect(run().status).toBe(0);
    expect(JSON.parse(await readFile(path.join(dist, "renders/a/a.json"), "utf8"))).toEqual({
      files: ["/renders/a/a-iso.png"],
      warnings: ["a.json"]
    });
  });

  it("fails on a page that names a home directory of another user", async () => {
    await plant("notes/index.html", "<p>kept in /home/someone/books/</p>");

    const result = run();

    expect(result.status).toBe(1);
    expect(result.stderr).toContain("index.html");
  });

  it("fails on a record that still names a home directory after the rewrite", async () => {
    await plant("renders/b/b.json", JSON.stringify({ warnings: ["/home/someone/b.json"] }));

    const result = run();

    expect(result.status).toBe(1);
    expect(result.stderr).toContain("b.json");
  });
});
