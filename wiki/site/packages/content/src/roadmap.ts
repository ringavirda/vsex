// remark-directive handler for `::roadmap` and `::roadmap{compact}`: reads the
// key's roadmap.json beside its wiki markdown and rewrites the directive into
// raw HTML (an mdast `html` node): the releases in order, each with its line
// and the stages that ship in it, or the stage chips. Static markup and CSS only; nothing on the page hydrates it.
import { readFile } from "node:fs/promises";
import { visit } from "unist-util-visit";
import type { LeafDirective } from "mdast-util-directive";
import type { Html, Parent, Root } from "mdast";
import { escapeHtml } from "./naming.js";

export type RoadmapState = "done" | "progress" | "planned";

const STATES: readonly RoadmapState[] = ["done", "progress", "planned"];

const STATE_LABELS: Record<RoadmapState, string> = {
  done: "Done",
  progress: "In progress",
  planned: "Planned"
};

export interface RoadmapRelease {
  id: string;
  title: string;
  // One sentence for a player: what the release means. No date.
  line: string;
}

export interface RoadmapItem {
  name: string;
  state: RoadmapState;
  // The release the item ships in: its own where it differs from its stage's.
  release: string;
  // The slug of the page that answers for the item, or null.
  page: string | null;
}

export interface RoadmapStage {
  title: string;
  // One sentence for a player: what the stage brings.
  summary: string;
  // The release the stage's items ship in unless an item names its own.
  release: string;
  items: RoadmapItem[];
}

export interface Roadmap {
  // In the order the page lists them.
  releases: RoadmapRelease[];
  stages: RoadmapStage[];
}

export interface RoadmapOptions {
  // Absolute path of the roadmap.json the page's directives read, or null for
  // a page with none behind it.
  file: string | null;
  // The workspace-relative form of `file`, which every warning and error names.
  source: string;
  // The route of the key's Roadmap page, which the compact chips link into;
  // null when the key has no such page.
  page: string | null;
  // The route an item's page answers at, or null for a slug the key has no page for; absent, no item links.
  itemRoute?: (slug: string) => string | null;
  warnings: string[];
  errors: string[];
  // The file read once per options object: the pages of one key share it, and
  // its warning or errors are reported on the first read only. Resolves to
  // null for a missing or invalid file.
  read?: Promise<Roadmap | null>;
}

export function defaultRoadmapOptions(warnings: string[], errors: string[] = []): RoadmapOptions {
  return { file: null, source: "", page: null, warnings, errors };
}

// The file's releases and stages, checked: null after one error per fault,
// naming the file. An empty release or stage list, a release with no id, title
// or line or an id used twice, a stage with no title, summary or items, a
// stage or item naming no release of the list (a stage must name one), an item
// state outside STATES or a missing item name are each an error.
export function parseRoadmap(text: string, source: string, errors: string[]): Roadmap | null {
  let data: unknown;
  try {
    data = JSON.parse(text);
  } catch (error) {
    errors.push(`roadmap ${source} is not valid JSON: ${(error as Error).message}`);
    return null;
  }
  const { releases, stages } = (data ?? {}) as { releases?: unknown; stages?: unknown };
  if (!Array.isArray(releases) || releases.length === 0) {
    errors.push(`roadmap ${source} has no releases`);
    return null;
  }
  if (!Array.isArray(stages) || stages.length === 0) {
    errors.push(`roadmap ${source} has no stages`);
    return null;
  }

  const before = errors.length;
  const filled = (value: unknown): value is string =>
    typeof value === "string" && value.trim() !== "";
  const ids = new Set<string>();
  const parsedReleases: RoadmapRelease[] = releases.map((raw: unknown, i) => {
    const release = (raw ?? {}) as { id?: unknown; title?: unknown; line?: unknown };
    const where = `release ${i + 1}${filled(release.id) ? ` "${release.id}"` : ""}`;
    if (!filled(release.id)) errors.push(`roadmap ${source}: ${where} has no id`);
    else if (ids.has(release.id)) errors.push(`roadmap ${source}: ${where} repeats an id`);
    else ids.add(release.id);
    if (!filled(release.title)) errors.push(`roadmap ${source}: ${where} has no title`);
    if (!filled(release.line)) errors.push(`roadmap ${source}: ${where} has no line`);
    return {
      id: filled(release.id) ? release.id : "",
      title: filled(release.title) ? release.title : "",
      line: filled(release.line) ? release.line : ""
    };
  });
  const known = [...ids].join(", ");
  const parsed: RoadmapStage[] = stages.map((raw: unknown, i) => {
    const stage = (raw ?? {}) as {
      title?: unknown;
      summary?: unknown;
      release?: unknown;
      items?: unknown;
    };
    const where = `stage ${i + 1}${filled(stage.title) ? ` "${stage.title}"` : ""}`;
    if (!filled(stage.title)) errors.push(`roadmap ${source}: ${where} has no title`);
    if (!filled(stage.summary)) errors.push(`roadmap ${source}: ${where} has no summary`);
    if (!filled(stage.release)) {
      errors.push(`roadmap ${source}: ${where} has no release (${known})`);
    } else if (!ids.has(stage.release)) {
      errors.push(`roadmap ${source}: ${where} has unknown release "${stage.release}" (${known})`);
    }
    const stageRelease = filled(stage.release) ? stage.release : "";
    const items = Array.isArray(stage.items) ? stage.items : [];
    if (items.length === 0) errors.push(`roadmap ${source}: ${where} has no items`);
    return {
      title: filled(stage.title) ? stage.title : "",
      summary: filled(stage.summary) ? stage.summary : "",
      release: stageRelease,
      items: items.map((rawItem: unknown) => {
        const item = (rawItem ?? {}) as {
          name?: unknown;
          state?: unknown;
          release?: unknown;
          page?: unknown;
        };
        if (!filled(item.name)) errors.push(`roadmap ${source}: ${where} has an item with no name`);
        if (!STATES.includes(item.state as RoadmapState)) {
          errors.push(
            `roadmap ${source}: ${where}, item "${String(item.name)}" has unknown state "${String(item.state)}" (done, progress or planned)`
          );
        }
        if (item.release !== undefined && (!filled(item.release) || !ids.has(item.release))) {
          errors.push(
            `roadmap ${source}: ${where}, item "${String(item.name)}" has unknown release "${typeof item.release === "string" ? item.release : ""}" (${known})`
          );
        }
        return {
          name: filled(item.name) ? item.name : "",
          state: item.state as RoadmapState,
          release: filled(item.release) ? item.release : stageRelease,
          page: filled(item.page) ? item.page : null
        };
      })
    };
  });
  return errors.length === before ? { releases: parsedReleases, stages: parsed } : null;
}

// Errors, one per fault naming the file, for the items whose page the build
// cannot place: a page in neither list, or an alpha item whose page only the
// Coming next side has. `current` and `coming` are the slugs of the two sides.
export function checkRoadmapPages(
  roadmap: Roadmap,
  source: string,
  current: ReadonlySet<string>,
  coming: ReadonlySet<string>,
  errors: string[]
): void {
  for (const [i, stage] of roadmap.stages.entries()) {
    for (const item of stage.items) {
      if (item.page === null) continue;
      const where = `roadmap ${source}: stage ${i + 1} "${stage.title}", item "${item.name}"`;
      if (!current.has(item.page) && !coming.has(item.page)) {
        errors.push(`${where} names page "${item.page}", which no page answers`);
      } else if (item.release === "alpha" && !current.has(item.page)) {
        errors.push(`${where} is alpha but its page "${item.page}" is on the Coming next side`);
      }
    }
  }
}

async function readRoadmap(options: RoadmapOptions): Promise<Roadmap | null> {
  if (options.file === null) {
    options.warnings.push("roadmap directive on a page with no roadmap file behind it");
    return null;
  }
  let text: string;
  try {
    text = await readFile(options.file, "utf8");
  } catch {
    options.warnings.push(
      `no roadmap file at ${options.source}: the roadmap directive draws nothing`
    );
    return null;
  }
  return parseRoadmap(text, options.source, options.errors);
}

export interface StageCounts {
  done: number;
  progress: number;
  total: number;
}

export function stageCounts(stage: Pick<RoadmapStage, "items">): StageCounts {
  return {
    done: stage.items.filter((item) => item.state === "done").length,
    progress: stage.items.filter((item) => item.state === "progress").length,
    total: stage.items.length
  };
}

// The index of the earliest stage with an item not done, or -1 when every
// stage is done.
export function currentStage(roadmap: Roadmap): number {
  return roadmap.stages.findIndex((stage) => stage.items.some((item) => item.state !== "done"));
}

// The anchor a stage answers at on the full roadmap: its place, from 1.
function stageId(index: number): string {
  return `stage-${index + 1}`;
}

function percent(part: number, whole: number): string {
  return `${Math.round((part / whole) * 1000) / 10}%`;
}

// The stage's bar: the done share filled, the share in progress hatched after it.
function bar(counts: StageCounts): string {
  const label = `${counts.done} of ${counts.total} done${counts.progress > 0 ? `, ${counts.progress} in progress` : ""}`;
  return (
    `<span class="roadmap-bar" role="img" aria-label="${label}">` +
    `<span class="roadmap-bar-done" style="width:${percent(counts.done, counts.total)}"></span>` +
    `<span class="roadmap-bar-progress" style="width:${percent(counts.progress, counts.total)}"></span>` +
    `</span>`
  );
}

function stageClass(index: number, current: number, counts: StageCounts): string {
  if (index === current) return "roadmap-current";
  if (counts.done === counts.total) return "roadmap-finished";
  return "roadmap-ahead";
}

function compactHtml(roadmap: Roadmap, page: string | null): string {
  const current = currentStage(roadmap);
  const chips = roadmap.stages.map((stage, i) => {
    const counts = stageCounts(stage);
    const inner =
      `<span class="roadmap-chip-head"><span class="roadmap-chip-number">${i + 1}</span>` +
      `<span class="roadmap-chip-count">${counts.done}/${counts.total}</span></span>` +
      bar(counts) +
      `<span class="roadmap-chip-title">${escapeHtml(stage.title)}</span>` +
      (i === current ? `<span class="roadmap-now">Now</span>` : "");
    const body =
      page !== null
        ? `<a class="roadmap-chip-link" href="${page}#${stageId(i)}" title="${escapeHtml(stage.title)}">${inner}</a>`
        : `<span class="roadmap-chip-link" title="${escapeHtml(stage.title)}">${inner}</span>`;
    return `<li class="roadmap-chip ${stageClass(i, current, counts)}">${body}</li>`;
  });
  const caption =
    current === -1
      ? "Every stage is done."
      : `Now: stage ${current + 1} of ${roadmap.stages.length}, ${escapeHtml(roadmap.stages[current]?.title ?? "")}.`;
  const more = page !== null ? ` <a href="${page}">The full roadmap</a>` : "";
  return (
    `<figure class="roadmap roadmap-compact">` +
    `<ol class="roadmap-chips">${chips.join("")}</ol>` +
    `<figcaption>${caption}${more}</figcaption>` +
    `</figure>`
  );
}

// A stage as one release shows it: only the items that ship in that release.
interface StageShare {
  index: number;
  stage: RoadmapStage;
  items: RoadmapItem[];
}

// The stages with an item in the release, in playthrough order; a stage whose
// items ship in two releases appears under each with its own items.
function sharesOf(roadmap: Roadmap, release: RoadmapRelease): StageShare[] {
  const shares: StageShare[] = [];
  roadmap.stages.forEach((stage, index) => {
    const items = stage.items.filter((item) => item.release === release.id);
    if (items.length > 0) shares.push({ index, stage, items });
  });
  return shares;
}

function itemName(item: RoadmapItem, itemRoute: RoadmapOptions["itemRoute"]): string {
  const to = item.page === null ? null : (itemRoute?.(item.page) ?? null);
  const name = escapeHtml(item.name);
  return to === null ? name : `<a href="${to}">${name}</a>`;
}

function fullHtml(roadmap: Roadmap, itemRoute: RoadmapOptions["itemRoute"]): string {
  const current = currentStage(roadmap);
  const shown = new Set<number>();
  let nowShown = false;
  const releases = roadmap.releases.map((release) => {
    const stages = sharesOf(roadmap, release).map(({ index, stage, items }) => {
      const counts = stageCounts({ items });
      const first = !shown.has(index);
      shown.add(index);
      // Now sits on the first share of the current stage that has work left.
      const now = index === current && !nowShown && counts.done < counts.total;
      if (now) nowShown = true;
      const entries = items.map(
        (item) =>
          `<li class="roadmap-item roadmap-${item.state}"><span class="roadmap-item-name">${itemName(item, itemRoute)}</span>` +
          `<span class="roadmap-state">${STATE_LABELS[item.state]}</span></li>`
      );
      const id = first ? stageId(index) : `${stageId(index)}-${release.id}`;
      return (
        `<li class="roadmap-stage ${stageClass(index, now ? index : -1, counts)}" id="${id}">` +
        `<span class="roadmap-marker" aria-hidden="true">${index + 1}</span>` +
        `<div class="roadmap-stage-body">` +
        `<h3>${escapeHtml(stage.title)}</h3>` +
        (now ? `<p class="roadmap-now">Now</p>` : "") +
        `<p class="roadmap-summary">${escapeHtml(stage.summary)}</p>` +
        `<div class="roadmap-stage-progress">${bar(counts)}<span class="roadmap-stage-count">${counts.done} of ${counts.total} done</span></div>` +
        `<ul class="roadmap-items">${entries.join("")}</ul>` +
        `</div></li>`
      );
    });
    return (
      `<section class="roadmap-release" id="release-${release.id}">` +
      `<h2>${escapeHtml(release.title)}</h2>` +
      `<p class="roadmap-release-line">${escapeHtml(release.line)}</p>` +
      (stages.length > 0 ? `<ol class="roadmap-stages">${stages.join("")}</ol>` : "") +
      `</section>`
    );
  });
  return `<figure class="roadmap roadmap-full">${releases.join("")}</figure>`;
}

interface Match {
  parent: Parent;
  index: number;
  node: LeafDirective;
}

export function roadmapDirective(options: RoadmapOptions) {
  return async (tree: Root): Promise<void> => {
    const matches: Match[] = [];
    visit(tree, "leafDirective", (node: LeafDirective, index, parent) => {
      if (node.name === "roadmap" && index !== undefined && parent !== undefined) {
        matches.push({ parent, index, node });
      }
    });
    if (matches.length === 0) return;

    options.read ??= readRoadmap(options);
    const roadmap = await options.read;
    // Spliced from the last match back, so an earlier index still points at its node.
    for (const { parent, index, node } of matches.reverse()) {
      if (roadmap === null) {
        parent.children.splice(index, 1);
        continue;
      }
      const compact =
        node.attributes?.["compact"] !== undefined && node.attributes["compact"] !== null;
      const html: Html = {
        type: "html",
        value: compact ? compactHtml(roadmap, options.page) : fullHtml(roadmap, options.itemRoute)
      };
      parent.children.splice(index, 1, html);
    }
  };
}
