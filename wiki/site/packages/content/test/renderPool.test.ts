import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cp, mkdtemp, readFile, rm } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { build } from "../src/build.js";
import { resetArtDigestsForTest } from "../src/cache.js";
import { recordRender, recordRenders, renderJobLimit, runRenderJobs, type RenderJob } from "../src/renderPool.js";
import { BLOCK_PPU, BLOCK_VIEWS, renderBlock, resetRenderCacheForTest } from "../src/renders.js";
import { resetSchematicCacheForTest } from "../src/schematic.js";
import { resetShapeCacheForTest } from "../src/shape.js";
import { readBuilt } from "./builtIndex.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");
const stub = path.resolve(here, "fixtures/stub-exlib-shapes.mjs");

function later(): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, 5));
}

describe("renderJobLimit", () => {
  // Fails if the default stops being half the cores, or the cap of 12 is lost.
  it("defaults to half the cores, from 1 to 12", () => {
    expect(renderJobLimit({}, 32)).toBe(12);
    expect(renderJobLimit({}, 16)).toBe(8);
    expect(renderJobLimit({}, 1)).toBe(1);
  });

  // Fails if EXWIKI_RENDER_JOBS is ignored, or a value that is no positive whole number is believed.
  it("is overridden by EXWIKI_RENDER_JOBS", () => {
    expect(renderJobLimit({ EXWIKI_RENDER_JOBS: "3" }, 32)).toBe(3);
    expect(renderJobLimit({ EXWIKI_RENDER_JOBS: "20" }, 32)).toBe(20);
    expect(renderJobLimit({ EXWIKI_RENDER_JOBS: "0" }, 8)).toBe(4);
    expect(renderJobLimit({ EXWIKI_RENDER_JOBS: "x" }, 8)).toBe(4);
  });
});

describe("runRenderJobs", () => {
  // Fails if the pool starts more jobs than its bound, or fewer than it could.
  it("never runs more than the limit at once, and fills the limit", async () => {
    let live = 0;
    let most = 0;
    const jobs: RenderJob[] = Array.from({ length: 12 }, (_, at) => ({
      key: String(at),
      run: async () => {
        live++;
        most = Math.max(most, live);
        await later();
        live--;
      }
    }));
    await runRenderJobs(jobs, { limit: 3, log: () => undefined });

    expect(most).toBe(3);
  });

  // Fails if jobs start out of list order.
  it("starts the jobs in list order", async () => {
    const started: string[] = [];
    const jobs: RenderJob[] = ["a", "b", "c", "d", "e"].map((key) => ({
      key,
      run: async () => {
        started.push(key);
        await later();
      }
    }));
    await runRenderJobs(jobs, { limit: 2, log: () => undefined });

    expect(started).toEqual(["a", "b", "c", "d", "e"]);
  });

  // Fails if one rejected job stops the others, or the rejection escapes the pool.
  it("runs on past a job that fails", async () => {
    const ran: string[] = [];
    const jobs: RenderJob[] = ["a", "b", "c"].map((key) => ({
      key,
      run: () => {
        ran.push(key);
        return key === "a" ? Promise.reject(new Error("boom")) : Promise.resolve();
      }
    }));
    await runRenderJobs(jobs, { limit: 1, log: () => undefined });

    expect(ran).toEqual(["a", "b", "c"]);
  });

  // Fails if progress is not a line every 25 renders, or the last render leaves no line.
  it("writes a progress line every 25 renders", async () => {
    const lines: string[] = [];
    let clock = 0;
    const jobs: RenderJob[] = Array.from({ length: 60 }, (_, at) => ({ key: String(at), run: () => Promise.resolve() }));
    await runRenderJobs(jobs, { limit: 4, log: (line) => lines.push(line), now: () => (clock += 1000) });

    expect(lines.map((line) => line.replace(/, .*/, ""))).toEqual(["renders 25/60", "renders 50/60", "renders 60/60"]);
    expect(lines[0]).toMatch(/, \d+s$/);
  });
});

describe("recordRenders", () => {
  // Fails if two pages asking one render record two jobs.
  it("records a render asked twice once, in the order first asked", async () => {
    const noop = (): Promise<void> => Promise.resolve();
    const jobs = await recordRenders(() => {
      recordRender({ key: "x", run: noop });
      recordRender({ key: "y", run: noop });
      recordRender({ key: "x", run: noop });
      return Promise.resolve();
    });

    expect(jobs.map((job) => job.key)).toEqual(["x", "y"]);
  });

  // Fails if a render asked outside a dry pass is kept for the next one.
  it("keeps nothing outside a dry pass", async () => {
    recordRender({ key: "z", run: () => Promise.resolve() });
    const jobs = await recordRenders(() => Promise.resolve());

    expect(jobs).toEqual([]);
  });
});

describe("a dry pass over a render", () => {
  // Fails if the dry pass draws, answers the stand-in a tool without the command would, or queues a cached render.
  it("queues the render without drawing and answers a failure", async () => {
    resetRenderCacheForTest();
    const scratch = await mkdtemp(path.join(os.tmpdir(), "exwiki-dry-"));
    try {
      const file = path.join(fixtureWorkspace, "mods/iiex/assets/iiex/blocktypes/engine/beam.json");
      const options = { publicDir: path.join(scratch, "renders"), shapesCommand: stub, views: BLOCK_VIEWS, ppu: BLOCK_PPU };
      process.env["STUB_LOG"] = path.join(scratch, "log");
      let answer: Awaited<ReturnType<typeof renderBlock>> | null = null;
      const jobs = await recordRenders(async () => {
        answer = await renderBlock(file, null, options);
      });

      expect(jobs).toHaveLength(1);
      expect(answer).toEqual({ kind: "failed", message: "" });
      expect(await readFile(process.env["STUB_LOG"], "utf8").catch(() => "")).not.toContain("block ");

      await runRenderJobs(jobs, { limit: 1, log: () => undefined });
      expect(await readFile(process.env["STUB_LOG"], "utf8")).toContain("block ");
      resetRenderCacheForTest();
      const again = await recordRenders(async () => {
        await renderBlock(file, null, options);
      });
      expect(again).toEqual([]);
    } finally {
      delete process.env["STUB_LOG"];
      await rm(scratch, { recursive: true, force: true });
    }
  });
});

describe("a build drawing ahead", () => {
  let scratch: string;
  let workspace: string;
  const saved = { install: process.env["VINTAGE_STORY"], jobs: process.env["EXWIKI_RENDER_JOBS"] };

  beforeEach(async () => {
    resetArtDigestsForTest();
    resetShapeCacheForTest();
    resetRenderCacheForTest();
    resetSchematicCacheForTest();
    scratch = await mkdtemp(path.join(os.tmpdir(), "exwiki-pool-"));
    workspace = path.join(scratch, "ws");
    await cp(fixtureWorkspace, workspace, { recursive: true });
    process.env["VINTAGE_STORY"] = path.join(workspace, ".game/1.22");
  });

  afterEach(async () => {
    if (saved.install === undefined) delete process.env["VINTAGE_STORY"];
    else process.env["VINTAGE_STORY"] = saved.install;
    if (saved.jobs === undefined) delete process.env["EXWIKI_RENDER_JOBS"];
    else process.env["EXWIKI_RENDER_JOBS"] = saved.jobs;
    delete process.env["STUB_FAIL"];
    delete process.env["STUB_LOG"];
    await rm(scratch, { recursive: true, force: true });
  });

  async function run(jobs: number, name: string) {
    process.env["EXWIKI_RENDER_JOBS"] = String(jobs);
    process.env["STUB_LOG"] = path.join(scratch, `${name}.log`);
    process.env["EXWIKI_RENDER_CACHE"] = path.join(scratch, `shared-${name}`);
    resetShapeCacheForTest();
    resetRenderCacheForTest();
    resetSchematicCacheForTest();
    const outDir = path.join(scratch, `content-${name}`);
    const result = await build({
      workspace,
      outDir,
      brandDir: path.join(scratch, `brand-${name}`),
      schematicsDir: path.join(scratch, `schematics-${name}`),
      rendersDir: path.join(scratch, `renders-${name}`),
      plantsDir: path.join(scratch, `plants-${name}`),
      shapesCommand: stub,
      pictures: true
    });
    const log = await readFile(process.env["STUB_LOG"], "utf8").catch(() => "");
    const calls = log
      .split("\n")
      .filter((line) => line !== "" && !line.startsWith("fingerprint"))
      .map((line) => line.replaceAll(`-${name}`, "-run"));
    const index = JSON.stringify(await readBuilt(path.join(outDir, "current", "iiex", "index.json")));
    const same = (lines: string[]): string[] => lines.map((line) => line.replaceAll(`-${name}`, "-run"));
    return { result: { warnings: same(result.warnings), errors: same(result.errors) }, calls, index };
  }

  // Fails if drawing ahead changes a page, a warning or the order of either, or a render shared by pages runs twice.
  it("builds what a single job builds, each render drawn once", async () => {
    const single = await run(1, "one");
    const pooled = await run(4, "four");

    expect(single.calls.length).toBeGreaterThan(0);
    expect(new Set(pooled.calls).size).toBe(pooled.calls.length);
    expect([...pooled.calls].sort()).toEqual([...single.calls].sort());
    expect(pooled.index).toBe(single.index);
    expect(pooled.result.warnings).toEqual(single.result.warnings);
    expect(pooled.result.errors).toEqual(single.result.errors);
  });

  // Fails if a render that failed ahead of the pages is lost, or reported against no page.
  it("still fails the build on a render the tool cannot make, naming its page", async () => {
    process.env["STUB_FAIL"] = "1";
    const single = await run(1, "one");
    const pooled = await run(4, "four");

    expect(pooled.result.errors.some((error) => error.includes("render failed for"))).toBe(true);
    expect(pooled.result.errors).toEqual(single.result.errors);
  });
});
