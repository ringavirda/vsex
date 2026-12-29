// Draws the shape tool's pictures ahead of the page loop. A dry pass over the
// pages records every render that is not cached yet instead of drawing it;
// the recorded renders then run through a bounded pool, and the real pass
// finds each one finished.
import os from "node:os";

export interface RenderJob {
  // The render's cache hash: two pages asking the same picture record one job.
  key: string;
  run: () => Promise<unknown>;
}

const MOST_JOBS = 12;

/**
 * How many renders run at once.
 *
 * @param env The environment; `EXWIKI_RENDER_JOBS` overrides the default.
 * @param cores The machine's parallelism.
 * @returns `EXWIKI_RENDER_JOBS` when it is a positive whole number; else half the cores, from 1 to 12.
 */
export function renderJobLimit(
  env: Record<string, string | undefined> = process.env,
  cores: number = os.availableParallelism()
): number {
  const asked = Number(env["EXWIKI_RENDER_JOBS"] ?? "");
  if (Number.isInteger(asked) && asked > 0) return asked;
  return Math.min(MOST_JOBS, Math.max(1, Math.floor(cores / 2)));
}

let recorded: Map<string, RenderJob> | null = null;

/** Whether a dry pass is recording renders; the render functions then queue their job and answer with a stand-in. */
export function recordingRenders(): boolean {
  return recorded !== null;
}

/**
 * Notes a render a dry pass asked for.
 *
 * @param job The render; a job whose key is already recorded is dropped.
 */
export function recordRender(job: RenderJob): void {
  if (recorded !== null && !recorded.has(job.key)) recorded.set(job.key, job);
}

/**
 * Runs `pass` with the render functions recording rather than drawing.
 *
 * @param pass The dry pass; nothing it reports may be kept.
 * @returns The renders it asked for, in the order first asked.
 */
export async function recordRenders(pass: () => Promise<void>): Promise<RenderJob[]> {
  recorded = new Map();
  try {
    await pass();
    return [...recorded.values()];
  } finally {
    recorded = null;
  }
}

export interface PoolOptions {
  limit: number;
  // A progress line is written every this many finished renders.
  every?: number;
  log?: (line: string) => void;
  now?: () => number;
}

/**
 * Runs the jobs, at most `limit` at once, started in list order. A job that
 * rejects does not stop the rest; its page meets the same failure when it
 * asks for the render again.
 *
 * @param jobs The renders, deduplicated by key.
 * @param options The bound, and where progress goes (`every` finished renders, default 25).
 */
export async function runRenderJobs(jobs: RenderJob[], options: PoolOptions): Promise<void> {
  const { limit, every = 25, log = (line) => process.stderr.write(`${line}\n`), now = Date.now } = options;
  const total = jobs.length;
  const started = now();
  let next = 0;
  let done = 0;
  const worker = async (): Promise<void> => {
    for (let job = jobs[next++]; job !== undefined; job = jobs[next++]) {
      try {
        await job.run();
      } catch {
        // reported by the page that asks again
      }
      done++;
      if (done % every === 0 || done === total) {
        log(`renders ${String(done)}/${String(total)}, ${String(Math.round((now() - started) / 1000))}s`);
      }
    }
  };
  await Promise.all(Array.from({ length: Math.min(limit, total) }, worker));
}
