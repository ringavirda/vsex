import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { chmod, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { openShapeTools, runTool } from "../src/shapeTool.js";

// A tool answering each request with its process id and how it was started. A first argument of `fail` is
// refused, `die` ends the batch process after its answer, and a tool named `old` knows no batch.
const TOOL = `#!/usr/bin/env node
const fs = require("node:fs");
const args = process.argv.slice(2);
const old = process.argv[1].endsWith("old");
fs.appendFileSync(process.argv[1] + ".starts", process.pid + " " + args[0] + "\\n");
if (args[0] !== "batch") {
  process.stdout.write("single " + process.pid);
} else if (old) {
  process.stderr.write("no such command: batch");
  process.exit(2);
} else if (process.argv[1].endsWith("noisy")) {
  process.stdout.write("not a reply\\n");
  setInterval(() => {}, 1000);
} else {
  require("node:readline").createInterface({ input: process.stdin }).on("line", (line) => {
    const [first] = JSON.parse(line);
    const code = first === "fail" ? 3 : 0;
    const reply = { code, stdout: "batch " + process.pid, stderr: code ? "refused" : "" };
    process.stdout.write(JSON.stringify(reply) + "\\n", () => { if (first === "die") process.exit(0); });
  });
}
`;

let root: string;
let release: (() => Promise<void>) | null;

async function tool(name: string): Promise<string> {
  const file = path.join(root, name);
  await writeFile(file, TOOL);
  await chmod(file, 0o755);
  return file;
}

async function starts(command: string): Promise<string[]> {
  return (await readFile(`${command}.starts`, "utf8")).trim().split("\n").map((line) => line.split(" ")[1]!);
}

function alive(pid: number): boolean {
  try {
    process.kill(pid, 0);
    return true;
  } catch {
    return false;
  }
}

const pidOf = (stdout: string): number => Number(stdout.split(" ")[1]);

async function gone(pid: number): Promise<void> {
  while (alive(pid)) await new Promise((resolve) => setTimeout(resolve, 5));
  await new Promise((resolve) => setTimeout(resolve, 50));
}

beforeEach(async () => {
  root = await mkdtemp(path.join(os.tmpdir(), "exwiki-batch-"));
  release = null;
});

afterEach(async () => {
  await release?.();
  await rm(root, { recursive: true, force: true });
});

describe("runTool", () => {
  // Fails if a held tool is started again for the next request, or started as batch outside a hold.
  it("draws two requests in one process while the tool is held, and one process each otherwise", async () => {
    const command = await tool("tool");
    expect((await runTool(command, ["render"])).stdout).toMatch(/^single /);
    release = openShapeTools();
    const first = (await runTool(command, ["render"])).stdout;
    expect(first).toMatch(/^batch /);
    expect((await runTool(command, ["block"])).stdout).toBe(first);
    expect(await starts(command)).toEqual(["render", "batch"]);
  });

  // Fails if a non-zero answer resolves, or loses what the tool wrote to stderr.
  it("rejects a refused request with the tool's stderr and keeps the process", async () => {
    const command = await tool("tool");
    release = openShapeTools();
    await expect(runTool(command, ["fail"])).rejects.toMatchObject({ code: 3, stderr: "refused" });
    expect((await runTool(command, ["render"])).stdout).toMatch(/^batch /);
    expect(await starts(command)).toEqual(["batch"]);
  });

  // Fails if a tool that answers no batch is not started once per request, or is asked for a batch again.
  it("falls back to one start per request for a tool without batch", async () => {
    const command = await tool("old");
    release = openShapeTools();
    expect((await runTool(command, ["render"])).stdout).toMatch(/^single /);
    expect((await runTool(command, ["block"])).stdout).toMatch(/^single /);
    expect(await starts(command)).toEqual(["batch", "render", "block"]);
  });

  // Fails if a process that answers something else is waited on forever.
  it("ends a batch process that answers no JSON and starts the tool once instead", async () => {
    const command = await tool("noisy");
    release = openShapeTools();
    expect((await runTool(command, ["render"])).stdout).toMatch(/^single /);
  });

  // Fails if a request to an exited process waits forever, or its exit turns batching off.
  it("starts the tool once for the request that finds its process gone, then batches again", async () => {
    const command = await tool("tool");
    release = openShapeTools();
    const first = (await runTool(command, ["die"])).stdout;
    await gone(pidOf(first));
    expect((await runTool(command, ["render"])).stdout).toMatch(/^single /);
    const next = (await runTool(command, ["render"])).stdout;
    expect(next).toMatch(/^batch /);
    expect(next).not.toBe(first);
  });

  // Fails if the last release leaves the process running, or an earlier one ends it.
  it("ends the process at the last release and not before", async () => {
    const command = await tool("tool");
    const outer = openShapeTools();
    const inner = openShapeTools();
    const pid = pidOf((await runTool(command, ["render"])).stdout);
    await inner();
    expect(pidOf((await runTool(command, ["render"])).stdout)).toBe(pid);
    await outer();
    expect(alive(pid)).toBe(false);
  });

  // Fails if a request in flight at the last release is not answered, or its process is left running.
  it("answers a request in flight at the last release and ends its process", async () => {
    const command = await tool("tool");
    const hold = openShapeTools();
    const pending = runTool(command, ["render"]);
    const released = hold();
    const { stdout } = await pending;
    expect(stdout).toMatch(/^batch /);
    await released;
    expect(alive(pidOf(stdout))).toBe(false);
  });
});
