// The shape tool as the content build runs it. While a build holds it open, requests go to `<command> batch`
// processes that stay up and draw one after another. A tool that answers no batch, and every request made
// outside a build, is started once per request.
import { execFile, spawn } from "node:child_process";
import { createInterface } from "node:readline";
import { promisify } from "node:util";

const run = promisify(execFile);

export interface ToolOutput {
  stdout: string;
  stderr: string;
}

interface Reply extends ToolOutput {
  code: number;
}

interface Worker {
  // Null when the process ended without answering.
  ask: (args: string[]) => Promise<Reply | null>;
  close: () => Promise<void>;
}

let holders = 0;
const idle = new Map<string, Worker[]>();
// The workers with a request in flight.
const busy = new Set<Worker>();
// The commands that have answered a batch request, and those found to take none.
const batching = new Set<string>();
const single = new Set<string>();

function start(command: string): Worker {
  const child = spawn(command, ["batch"], { stdio: ["pipe", "pipe", "ignore"] });
  let waiting: ((reply: Reply | null) => void) | null = null;
  let dead = false;
  const answer = (reply: Reply | null): void => {
    const resolve = waiting;
    waiting = null;
    resolve?.(reply);
  };
  const ended = new Promise<void>((resolve) => {
    const end = (): void => {
      dead = true;
      answer(null);
      resolve();
    };
    child.on("error", end);
    child.on("close", end);
  });
  child.stdin.on("error", () => undefined);
  createInterface({ input: child.stdout }).on("line", (line) => {
    try {
      answer(JSON.parse(line) as Reply);
    } catch {
      child.kill();
    }
  });
  return {
    ask: (args) =>
      new Promise((resolve) => {
        if (dead) {
          resolve(null);
          return;
        }
        waiting = resolve;
        child.stdin.write(`${JSON.stringify(args)}\n`);
      }),
    close: () => {
      child.stdin.end();
      return ended;
    }
  };
}

/**
 * Holds batch processes of the shape tool open, so later {@link runTool} calls share them. The files the tool
 * reads must not change while they are held.
 *
 * @returns Releases the hold; the last release ends the processes and resolves when they have exited.
 */
export function openShapeTools(): () => Promise<void> {
  holders++;
  return async () => {
    if (--holders > 0) return;
    const workers = [...idle.values(), ...busy].flat();
    idle.clear();
    busy.clear();
    batching.clear();
    single.clear();
    await Promise.all(workers.map((worker) => worker.close()));
  };
}

/**
 * One command of the shape tool.
 *
 * @param command The tool's executable.
 * @param args Its arguments, the command's name first.
 * @returns What it printed.
 * @throws When it exits non-zero or cannot be started; the error's `stderr` holds what it wrote there.
 */
export async function runTool(command: string, args: string[]): Promise<ToolOutput> {
  if (holders > 0 && !single.has(command)) {
    const worker = idle.get(command)?.pop() ?? start(command);
    busy.add(worker);
    const reply = await worker.ask(args);
    // False once the last release has taken the worker to close it.
    const held = busy.delete(worker);
    if (reply !== null) {
      if (held) {
        batching.add(command);
        idle.set(command, [...(idle.get(command) ?? []), worker]);
      }
      if (reply.code !== 0) {
        const message = `Command failed: ${command} ${args.join(" ")}\n${reply.stderr}`;
        throw Object.assign(new Error(message), { code: reply.code, stderr: reply.stderr });
      }
      return { stdout: reply.stdout, stderr: reply.stderr };
    }
    if (held && !batching.has(command)) single.add(command);
  }
  return run(command, args, { encoding: "utf8" });
}
