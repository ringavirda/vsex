import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cp, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { existsSync } from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { build, type PageIndex } from "../src/build.js";
import { preflightRefusals, STATUS_FILE, statusRefusals, type BuildStatus } from "../src/distGuard.js";
import { resetArtDigestsForTest } from "../src/cache.js";
import { resetRenderCacheForTest } from "../src/renders.js";
import { resetSchematicCacheForTest } from "../src/schematic.js";
import { resetShapeCacheForTest } from "../src/shape.js";
import { readBuilt } from "./builtIndex.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");

let scratch: string;
let workspace: string;
let outDir: string;
const saved = { install: process.env["VINTAGE_STORY"] };

beforeEach(async () => {
  resetArtDigestsForTest();
  resetShapeCacheForTest();
  resetRenderCacheForTest();
  resetSchematicCacheForTest();
  scratch = await mkdtemp(path.join(os.tmpdir(), "exwiki-pictures-"));
  workspace = path.join(scratch, "ws");
  await cp(fixtureWorkspace, workspace, { recursive: true });
  outDir = path.join(scratch, "content");
  process.env["VINTAGE_STORY"] = path.join(workspace, ".game/1.22");
});

afterEach(async () => {
  if (saved.install === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = saved.install;
  delete process.env["STUB_FAIL"];
  await rm(scratch, { recursive: true, force: true });
});

function run(extra: { shapesCommand?: string; pictures?: boolean } = {}) {
  return build({
    workspace,
    outDir,
    brandDir: path.join(scratch, "brand"),
    schematicsDir: path.join(scratch, "schematics"),
    rendersDir: path.join(scratch, "renders"),
    plantsDir: path.join(scratch, "plants"),
    shapesCommand: stub,
    pictures: true,
    ...extra
  });
}

async function status(): Promise<BuildStatus> {
  return JSON.parse(await readFile(path.join(outDir, STATUS_FILE), "utf8")) as BuildStatus;
}

describe("a run that requires its pictures", () => {
  // Fails if the tool probe is dropped: a tool that is switched off would build every page without a picture.
  it("refuses when the shape tool is off", async () => {
    const result = await run({ shapesCommand: "/bin/false" });

    expect(result.errors).toHaveLength(1);
    expect(result.errors[0]).toContain('the shape tool "/bin/false" does not answer');
    expect(result.written).toEqual([]);
    expect(await status()).toEqual({ pictures: true, errors: 1 });
  });

  // Fails if the game lang check is dropped: vanilla codes would be named from their spelling.
  it("refuses when the game lang is missing", async () => {
    delete process.env["VINTAGE_STORY"];
    await rm(path.join(workspace, ".game"), { recursive: true, force: true });
    const result = await run();

    expect(result.errors).toHaveLength(1);
    expect(result.errors[0]).toContain("the game lang is not found");
    expect(result.written).toEqual([]);
    expect(await status()).toEqual({ pictures: true, errors: 1 });
  });

  // Fails if the status records no error count, or leaves an older green run's status in place.
  it("records the errors of a run that ended with one", async () => {
    await mkdir(outDir, { recursive: true });
    await writeFile(path.join(outDir, STATUS_FILE), '{"pictures":true,"errors":0}\n');
    const page = path.join(workspace, "wiki/pages/iiex/Broken.md");
    await writeFile(page, '# Broken\n\n::shape{file="shapes-finished/none.json"}\n');
    const result = await run();

    expect(result.errors.some((error) => error.includes("::shape{file=\"shapes-finished/none.json\"}"))).toBe(true);
    expect((await status()).errors).toBe(result.errors.length);
    expect((await status()).errors).toBeGreaterThan(0);
  });

  // Fails if a refused directive is a warning only, or its page is left out of the message.
  it("fails the build on a ::shape that cannot be drawn and prints nothing of it", async () => {
    const page = path.join(workspace, "wiki/pages/iiex/Broken.md");
    await writeFile(page, '# Broken\n\nBefore.\n\n::shape{file="shapes-finished/none.json"}\n\n::schematic{code="nope:thing"}\n');
    const result = await run();

    const own = result.errors.filter((error) => error.includes("none.json") || error.includes("nope:thing")).sort();
    expect(own).toHaveLength(2);
    expect(own[0]).toMatch(/^current\/iiex: Broken: ::schematic/);
    expect(own[1]).toMatch(/^current\/iiex: Broken: ::shape/);
    const built = (await readBuilt(path.join(outDir, "current", "iiex", "index.json"))) as PageIndex;
    const html = JSON.stringify(built.pages.find((entry) => entry.slug === "Broken"));
    expect(html).toContain("Before.");
    expect(html).not.toContain("::shape");
    expect(html).not.toContain("::schematic");
  });

  // Fails if a render the tool fails is a warning only: the pages would build without their pictures.
  it("fails the build on a render the tool cannot make", async () => {
    process.env["STUB_FAIL"] = "1";
    const result = await run();

    expect(result.errors.some((error) => error.includes("render failed for"))).toBe(true);
    const loose = await run({ pictures: false });
    expect(loose.errors.some((error) => error.includes("render failed for"))).toBe(false);
    expect(loose.warnings.some((warning) => warning.includes("render failed for"))).toBe(true);
  });

  // Fails if the game-name record is only reported as a warning, or is not read when the lang is present.
  it("fails the build on a vanilla code the game lang does not name", async () => {
    const page = path.join(workspace, "wiki/pages/iiex/Names.md");
    await writeFile(page, "# Names\n\nBody.\n");
    const lang = path.join(workspace, ".game/1.22/assets/game/lang/en.json");
    expect(existsSync(lang)).toBe(true);
    const result = await run();
    const strict = result.errors.filter((error) => error.startsWith("vanilla code "));
    const loose = await run({ pictures: false });

    expect(loose.errors.filter((error) => error.startsWith("vanilla code "))).toEqual([]);
    expect(strict.length).toBeGreaterThan(0);
    expect(strict.every((error) => error.includes("game:"))).toBe(true);
    expect(loose.warnings.filter((warning) => warning.startsWith("vanilla code ")).length).toBe(strict.length);
  });
});

describe("a run without pictures", () => {
  // Fails if the guards run for a run that did not ask for them.
  it("builds with the shape tool off and records that it had none", async () => {
    const result = await run({ shapesCommand: "/bin/false", pictures: false });

    expect(result.errors.filter((error) => error.includes("shape tool"))).toEqual([]);
    expect(await status()).toEqual({ pictures: false, errors: result.errors.length });
  });
});

describe("the dist guard", () => {
  // Fails if a run set to skip its pictures is let through.
  it("refuses a dist from a run set to skip its pictures", async () => {
    const refusals = await preflightRefusals({ EXWIKI_NO_PICTURES: "1" }, "/bin/false");

    expect(refusals[0]).toContain("EXWIKI_NO_PICTURES=1");
  });

  // Fails if the tool is not probed, or the probe takes /bin/false for a tool.
  it("refuses a dist when the shape tool does not answer", async () => {
    const refusals = await preflightRefusals({}, "/bin/false");

    expect(refusals.some((line) => line.includes('the shape tool "/bin/false"'))).toBe(true);
  });

  // Fails if a missing status passes, as a dist from a content run that never ended would.
  it("refuses content with no status", async () => {
    expect((await statusRefusals(outDir))[0]).toContain("build-status.json is missing");
  });

  // Fails if the error count is not read: a dist made after a content error is what the guard exists to stop.
  it("refuses content that ended with an error, and content made without pictures", async () => {
    await mkdir(outDir, { recursive: true });
    await writeFile(path.join(outDir, STATUS_FILE), '{"pictures":true,"errors":4}\n');
    expect(await statusRefusals(outDir)).toEqual(["the content run ended with 4 error(s)"]);
    await writeFile(path.join(outDir, STATUS_FILE), '{"pictures":false,"errors":0}\n');
    expect(await statusRefusals(outDir)).toEqual(["the content run was made without its pictures"]);
  });

  // Fails if a clean status is refused.
  it("passes content of a clean run that had its pictures", async () => {
    await mkdir(outDir, { recursive: true });
    await writeFile(path.join(outDir, STATUS_FILE), '{"pictures":true,"errors":0}\n');
    expect(await statusRefusals(outDir)).toEqual([]);
  });
});
