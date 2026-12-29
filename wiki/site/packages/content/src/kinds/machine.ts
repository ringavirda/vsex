// The machine and station page: the writer's lead and blocks (`:::before`, `:::build`, `:::run`,
// `:::wrong`) in the frame the kind gives them, with the build, what the machine makes and its numbers
// read from the golden, the route export and `values.json`. A block with nothing to show is not
// written, and the jump bar names the blocks that are.
import { visit } from "unist-util-visit";
import type { ContainerDirective } from "mdast-util-directive";
import type { BlockContent, Blockquote, List, ListItem, Paragraph, Parent, Root, RootContent } from "mdast";
import type { ConstructionStage } from "../catalogue.js";
import { escapeHtml } from "../naming.js";
import type { RouteStep } from "../routes.js";
import { matchesSelector } from "../selectors.js";
import { STRINGS } from "../strings.js";

export const MACHINE_CONTAINERS = ["before", "opening", "build", "run"] as const;

const BLOCK = /^:::(before|build|run|wrong)[ \t]*\r?\n([\s\S]*?)\r?\n:::[ \t]*$/gm;

type Marked<T> = T & { data?: { hName?: string; hProperties?: Record<string, unknown> } };

function mark<T extends Parent>(node: T, hName: string, properties: Record<string, string | string[]> = {}): T {
  const marked: Marked<T> = node;
  marked.data = { ...marked.data, hName, hProperties: properties };
  return node;
}

/**
 * Takes the machine's hand-written blocks out of a body.
 *
 * @param body The body, frontmatter already removed.
 * @returns The body without the blocks, and the markdown inside each block by name
 *   (`before`, `build`, `run`, `wrong`); a block named twice keeps the later one.
 */
export function takeBlocks(body: string): { rest: string; blocks: Map<string, string> } {
  const blocks = new Map<string, string>();
  const rest = body.replace(BLOCK, (_, name: string, text: string) => {
    blocks.set(name, text.trim());
    return "";
  });
  return { rest, blocks };
}

export interface NumberRow {
  label: string;
  // A name in `values.json`.
  value: string;
  unit?: string;
}

export interface MachineFront {
  // The names of a block's built stages in build order, by the block's code as `::takes` writes it.
  stages: Map<string, string[]>;
  // The picture names of a block's kinds, by the block's code as `stages` writes it: the page shows
  // `images/<page>-<name>.webp` under the block's build heading for each.
  pictures: Map<string, string[]>;
  numbers: NumberRow[];
}

/**
 * The static `::shape` directives of a body: the ones that draw a page's own thing, which the pictures of
 * its kind already show. A directive with `anim=` is a drawing of a motion and is left out.
 *
 * @param body The page's body.
 * @returns The `file` of each static directive, in order.
 */
export function staticShapes(body: string): string[] {
  return [...body.matchAll(/^::shape\{([^}\n]*)\}[ \t]*$/gm)]
    .filter((match) => !/\banim=/.test(match[1] ?? ""))
    .map((match) => /\bfile="([^"]*)"/.exec(match[1] ?? "")?.[1] ?? "");
}

function namesByCode(written: unknown, field: string, page: string, errors: string[]): Map<string, string[]> {
  const names = new Map<string, string[]>();
  if (written === undefined) return names;
  if (written === null || typeof written !== "object" || Array.isArray(written)) {
    errors.push(`${page}: ${field} is not a map of block code to a list of names`);
    return names;
  }
  for (const [code, list] of Object.entries(written)) {
    if (Array.isArray(list) && list.every((name) => typeof name === "string")) names.set(code, list);
    else errors.push(`${page}: ${field} of ${code} is not a list of names`);
  }
  return names;
}

/**
 * Reads the frontmatter of a machine or station page.
 *
 * @param data The parsed frontmatter: `stages` and `pictures` (block code to list of names) and `numbers` (a list of
 *   `{label, value, unit}`, `value` naming a value of `values.json`).
 * @param page The page's name, for the messages.
 * @param errors Receives a message for a field of the wrong shape.
 * @returns What the page names; empty where the field is missing or unreadable.
 */
export function readFront(data: Record<string, unknown>, page: string, errors: string[]): MachineFront {
  const stages = namesByCode(data["stages"], "stages", page, errors);
  const pictures = namesByCode(data["pictures"], "pictures", page, errors);
  const numbers: NumberRow[] = [];
  const rows = data["numbers"];
  if (rows !== undefined) {
    if (!Array.isArray(rows)) errors.push(`${page}: numbers is not a list`);
    else {
      for (const row of rows as unknown[]) {
        const entry = row as { label?: unknown; value?: unknown; unit?: unknown } | null;
        if (typeof entry?.label !== "string" || typeof entry.value !== "string") {
          errors.push(`${page}: a row of numbers has no label and value`);
        } else {
          numbers.push({ label: entry.label, value: entry.value, ...(typeof entry.unit === "string" ? { unit: entry.unit } : {}) });
        }
      }
    }
  }
  return { stages, pictures, numbers };
}

/** Whether a stage is built by the player: it takes materials or asks for a tool. */
export function isBuilt(stage: ConstructionStage): boolean {
  return stage.stacks.length > 0 || stage.tool !== undefined;
}

export interface StageCard {
  // Index of the stage in the golden, the free first stage being 0.
  index: number;
  name: string;
  // Markup of the stage's picture; empty for none.
  picture: string;
  takes: string;
  // The tool's name; empty for a stage that asks for none.
  tool: string;
}

/**
 * The names of a block's built stages.
 *
 * @param listed The names the frontmatter gives; undefined where it gives none.
 * @param built The count of built stages.
 * @param block The block's code, for the messages.
 * @param page The page's name, for the messages.
 * @param report Receives the error of a list of the wrong length, and in `missing` the page of a block with built stages and no list.
 * @returns One name for each built stage: the listed ones, else "Stage N".
 */
export function stageNames(
  listed: string[] | undefined,
  built: number,
  block: string,
  page: string,
  report: { errors: string[]; missing: string[] }
): string[] {
  const fallback = Array.from({ length: built }, (_, at) => STRINGS.machinePage.stage.replace("{n}", String(at + 1)));
  if (listed === undefined) {
    if (built > 0) report.missing.push(page);
    return fallback;
  }
  if (listed.length !== built) {
    report.errors.push(`${page}: stages of ${block} lists ${listed.length} names, the block has ${built} built stages`);
    return fallback;
  }
  return listed;
}

export interface KindPicture {
  // Path of the picture under the page's folder.
  src: string;
  label: string;
}

export interface BuildGroup {
  title: string;
  // One picture for each kind the block is made in; empty for a block with one look.
  pictures: KindPicture[];
  // The recipes that make the block, as markup.
  recipes: string;
  // Every way to make the block's codes that the route export knows, as markup; empty when no code has two.
  ways: string;
  cards: StageCard[];
  // The line that adds the stages up; empty where `whole` says the same and the frame.
  total: string;
}

export interface MakesRow {
  // The bare code made, the tail of the row's anchor.
  code?: string;
  // The group the row folds under in a long table.
  group?: string;
  makes: string;
  from: string;
  work: string;
}

export interface MachineParts {
  kind: "machine" | "station";
  // The writer's lead, markdown.
  lead: string;
  // Markup of the finished thing.
  picture: string;
  before: string;
  build: string;
  groups: BuildGroup[];
  // Everything the finished thing takes, as markup under its own heading; empty when the routes sum no block of the page.
  whole: string;
  run: string;
  wrong: string;
  makes: MakesRow[];
  // The linked names of what the machine's work leaves over, as markup; empty when it leaves nothing.
  byproducts: string;
  // The ways to make the things the machine makes that have no page of their own, as markup.
  elsewhere: string;
  numbers: { label: string; value: string }[];
  // The writer's text after the blocks, markdown.
  rest: string;
}

function card(entry: StageCard, number: number): string {
  const picture = entry.picture === "" ? "" : `<span class="pic">${entry.picture}</span>`;
  const tool = entry.tool === "" ? "" : `<span class="tool">${escapeHtml(entry.tool)}</span>`;
  return `<li>${picture}<div><b>${number}. ${escapeHtml(entry.name)}</b>${entry.takes}${tool}</div></li>`;
}

/** The label under a kind's picture: its name, capitalised. */
export function kindLabel(name: string): string {
  return name.charAt(0).toUpperCase() + name.slice(1);
}

function kindsHtml(pictures: KindPicture[]): string {
  if (pictures.length === 0) return "";
  const figures = pictures.map((one) => `<figure><span class="pic"><img src="${escapeHtml(one.src)}" alt="${escapeHtml(one.label)}"></span><figcaption>${escapeHtml(one.label)}</figcaption></figure>`);
  return `<div class="kinds">${figures.join("")}</div>`;
}

// The kind pictures, recipes and ways that make the thing, under their own heading: a group with none has nothing
// here, and a heading over each group appears only where more than one group has something.
function craftHtml(parts: MachineParts): string {
  const made = parts.groups.filter((group) => group.recipes !== "" || group.pictures.length > 0 || group.ways !== "");
  if (made.length === 0) return "";
  const ways = (group: BuildGroup): string =>
    group.ways === "" ? "" : `<p class="waystitle">${escapeHtml(STRINGS.machinePage.ways)}</p>\n\n${group.ways}`;
  const body = made
    .map((group) => `${made.length > 1 ? `<h4>${escapeHtml(group.title)}</h4>\n\n` : ""}${[kindsHtml(group.pictures), group.recipes, ways(group)].filter((part) => part !== "").join("\n\n")}`)
    .join("\n");
  return `<h3>${escapeHtml(STRINGS.machinePage.craft)}</h3>\n\n${body}`;
}

// The stages raised by right click, a heading over each group that has any; a group with none has no heading.
function stagesHtml(parts: MachineParts): string {
  const built = parts.groups.filter((group) => group.cards.length > 0);
  if (built.length === 0) return "";
  const groups = built.map((group) => {
    const cards = `<ol class="stages">${group.cards.map((entry, at) => card(entry, at + 1)).join("")}</ol>`;
    return `<h3>${escapeHtml(group.title)}</h3>\n\n${cards}\n${group.total}\n`;
  });
  return [STRINGS.machinePage.buildIntro, ...groups].join("\n\n");
}

// A table of fewer rows than this stays whole.
const FOLD_ROWS = 15;

function makesHtml(rows: MakesRow[]): string {
  const head = STRINGS.machinePage.makesHead;
  const worked = rows.some((row) => row.work !== "");
  const cells = (tag: string, row: MakesRow): string =>
    [row.makes, row.from, ...(worked ? [row.work] : [])].map((cell) => `<${tag}>${cell}</${tag}>`).join("");
  const titles = { makes: escapeHtml(head.makes), from: escapeHtml(head.from), work: escapeHtml(head.work) };
  const seen = new Map<string, number>();
  const anchor = (row: MakesRow): string => {
    if (row.code === undefined) return "";
    const count = (seen.get(row.code) ?? 0) + 1;
    seen.set(row.code, count);
    return ` id="make-${escapeHtml(row.code)}${count === 1 ? "" : `-${count}`}"`;
  };
  const table = (held: MakesRow[]): string => {
    const body = held.map((row) => `<tr${anchor(row)}>${cells("td", row)}</tr>`).join("");
    return `<table class="makes"><thead><tr>${cells("th", titles)}</tr></thead><tbody>${body}</tbody></table>`;
  };
  if (rows.length < FOLD_ROWS || rows.every((row) => row.group === undefined)) return table(rows);
  const groups = new Map<string, MakesRow[]>();
  for (const row of rows) groups.set(row.group ?? "", [...(groups.get(row.group ?? "") ?? []), row]);
  const other = STRINGS.machinePage.otherParts;
  const lone = [...groups].filter(([, held]) => held.length === 1);
  if (lone.length > 1) {
    for (const [name] of lone) groups.delete(name);
    groups.set(other, lone.flatMap(([, held]) => held));
  }
  return [...groups]
    .sort(([a], [b]) => Number(a === other) - Number(b === other) || a.localeCompare(b))
    .map(([name, held]) => `<details class="makes-group"><summary>${escapeHtml(name)} (${held.length})</summary>${table(held)}</details>`)
    .join("");
}

function numbersHtml(rows: { label: string; value: string }[]): string {
  const items = rows.map((row) => `<div><dt>${escapeHtml(row.label)}</dt><dd>${escapeHtml(row.value)}</dd></div>`).join("");
  return `<dl class="figures">${items}</dl>`;
}

/**
 * The page's body: the lead, the jump bar and the blocks that have something to show.
 *
 * @param parts What each block holds.
 * @returns Markdown with markup in it, the writer's containers kept for the directive plugin to frame;
 *   the whole page stands in `<div class="machine">`.
 */
export function machineBody(parts: MachineParts): string {
  const text = STRINGS.machinePage;
  const sections: { id: string; label: string; text: string }[] = [];
  const container = (name: string, inner: string): string => `:::${name}\n${inner}\n:::`;

  const hasBefore = parts.before !== "";
  if (hasBefore) sections.push({ id: "before", label: text.jump.before, text: container("before", [parts.picture, parts.before].filter((part) => part !== "").join("\n\n")) });
  const buildText = [parts.build, craftHtml(parts), stagesHtml(parts), parts.whole].filter((part) => part.trim() !== "").join("\n\n");
  if (parts.whole !== "" || parts.groups.some((group) => group.recipes !== "" || group.cards.length > 0 || group.pictures.length > 0 || group.ways !== "")) {
    sections.push({ id: "build", label: text.jump.build, text: container("build", buildText) });
  } else if (parts.build !== "") sections.push({ id: "build", label: text.jump.build, text: container("build", parts.build) });
  if (parts.run !== "") sections.push({ id: "run", label: text.jump.run, text: container("run", parts.run) });
  const elsewhere = parts.elsewhere === "" ? "" : `\n\n<h3>${escapeHtml(text.waysElsewhere)}</h3>\n\n${parts.elsewhere}`;
  const left = parts.byproducts === "" ? "" : `\n\n<p class="byproducts">${text.byproducts.replace("{list}", parts.byproducts)}</p>`;
  const table = `${parts.makes.length === 0 ? "" : `\n\n${makesHtml(parts.makes)}`}${left}`;
  const makes: typeof sections =
    table === "" && elsewhere === "" ? [] : [{ id: "makes", label: text.jump.makes, text: `<section id="makes">\n\n## ${text.makes}${table}${elsewhere}\n\n</section>` }];
  const wrong: typeof sections = parts.wrong === "" ? [] : [{ id: "wrong", label: text.jump.wrong, text: container("wrong", parts.wrong) }];
  if (parts.kind === "station") sections.push(...makes, ...wrong);
  else sections.push(...wrong, ...makes);
  if (parts.numbers.length > 0) {
    sections.push({ id: "numbers", label: text.jump.numbers, text: `<section id="numbers">\n\n## ${text.numbers}\n\n${numbersHtml(parts.numbers)}\n\n</section>` });
  }

  const jump = sections.length < 2 ? "" : `<nav class="jump">${sections.map((section) => `<a href="#${section.id}">${escapeHtml(section.label)}</a>`).join("")}</nav>`;
  const opening = hasBefore || parts.picture === "" ? "" : container("opening", [parts.picture, parts.lead].filter((part) => part.trim() !== "").join("\n\n"));
  const lead = opening === "" ? parts.lead : "";
  const inner = [lead, opening, jump, ...sections.map((section) => section.text), parts.rest]
    .map((part) => part.trim())
    .filter((part) => part !== "")
    .join("\n\n");
  return `<div class="machine">\n\n${inner}\n\n</div>`;
}

function isStationOf(station: string, codes: string[]): boolean {
  if (station.includes("*")) return codes.some((code) => matchesSelector(station, code));
  const bare = station.slice(station.indexOf(":") + 1);
  return codes.some((code) => {
    const own = code.slice(code.indexOf(":") + 1);
    return own === bare || own.split("-").includes(bare) || bare.split("-").includes(own);
  });
}

/**
 * The route steps a page's machine does.
 *
 * @param steps The steps of the route export.
 * @param codes The codes of the page's blocks, `domain:code`, turned variants as they are.
 * @returns The steps whose station is one of the blocks: a station with a `*` matches as a selector, any other
 *   when it equals a block code or one of its dash-separated segments; steps without a station never match.
 */
export function stepsOfMachine(steps: RouteStep[], codes: string[]): RouteStep[] {
  return steps.filter((step) => step.station !== undefined && isStationOf(step.station, codes));
}

// Scrap a job leaves over, never what the job is done for.
function isByproduct(code: string): boolean {
  return /^(cuttings-.*|metalbit-.*|millscale|slag|tapcinder)$/.test(code.slice(code.indexOf(":") + 1));
}

/**
 * The scrap a machine's work leaves over that no row of `makesRows` names.
 *
 * @param steps The steps of the machine.
 * @returns The codes of cuttings, metal bits, mill scale, slag and tap cinder that only steps making scrap have, in
 *   the order of the steps, a code once for each step that has it.
 */
export function byproductsOf(steps: RouteStep[]): string[] {
  const leftBy = (step: RouteStep): string[] => (step.byproducts ?? []).map((left) => left.code);
  const inRows = new Set(steps.filter((step) => !isByproduct(step.makes.code)).flatMap(leftBy));
  return steps
    .filter((step) => isByproduct(step.makes.code))
    .flatMap((step) => [step.makes.code, ...leftBy(step)])
    .filter((code) => isByproduct(code) && !inRows.has(code));
}

export interface MakesContext {
  // The linked name of a code.
  item(code: string): string;
  // The plain name of a tool's code.
  tool(code: string): string;
  // The group of a made code; absent leaves the table whole.
  group?(code: string): string;
}

/**
 * Whether a step only takes a piece into its machine as the work item it is rolled as: nothing comes out to hold.
 *
 * @param step A step; `feed` is set by the export on such a step.
 */
export function isFeed(step: RouteStep & { feed?: boolean }): boolean {
  return step.feed === true;
}

/**
 * One table row for each step that makes something other than scrap or a fed work item: what it makes with the scrap it leaves, what it
 * takes and the work it does.
 *
 * @param steps The steps of the machine.
 * @param codes The codes of the page's blocks, as given to `stepsOfMachine`; a row leaves the machine itself out of
 *   what it takes.
 * @param context Names the codes.
 * @returns The rows in the order of the steps.
 */
export function makesRows(steps: RouteStep[], codes: string[], context: MakesContext): MakesRow[] {
  const labels = STRINGS.machinePage;
  return steps.filter((step) => !isByproduct(step.makes.code) && !isFeed(step)).map((step) => {
    const said = step.takes
      .filter((take) => take.bed !== true)
      .filter((take) => take.kept !== true || !isStationOf(take.code, codes))
      .map((take) => {
        const amount = `${take.count}${take.unit === undefined ? "" : ` ${take.unit}`}`;
        const lone = take.kept === true && take.count === 1 && take.unit === undefined;
        return `${lone ? "" : `${amount} `}${context.item(take.code)}${take.kept === true ? ` (${labels.kept})` : ""}`;
      })
      .join(", ");
    const bed = step.takes.filter((take) => take.bed === true).map((take) => `${take.count} ${context.item(take.code)}`);
    const from = bed.length === 0 ? said : labels.bed.replace("{from}", said).replace("{bed}", bed.join(", "));
    const work = [
      ...(step.work ?? []).map((job) => {
        const parts: string[] = [];
        if (job.tool !== undefined) parts.push(escapeHtml(context.tool(job.tool)));
        else if (job.hits !== undefined) parts.push(escapeHtml(labels.bareHands));
        if (job.hits !== undefined) parts.push((job.hits === 1 ? labels.hit : labels.hits).replace("{n}", String(job.hits)));
        if (job.seconds !== undefined) parts.push(labels.seconds.replace("{n}", String(job.seconds)));
        if (job.passes !== undefined) parts.push(labels.passes.replace("{gaps}", job.passes.join(", ")));
        return parts.join(", ");
      }),
      ...(step.heat === undefined ? [] : [labels.heat.replace("{n}", String(step.heat))])
    ]
      .filter((part) => part !== "")
      .join("; ");
    const scrap = (step.byproducts ?? []).filter((left) => isByproduct(left.code)).map((left) => `${left.count} ${context.item(left.code)}`);
    const leaves = scrap.length === 0 ? "" : `<br>${labels.byproduct.replace("{list}", scrap.join(", "))}`;
    return {
      code: step.makes.code.slice(step.makes.code.indexOf(":") + 1),
      ...(context.group === undefined ? {} : { group: context.group(step.makes.code) }),
      makes: `${step.makes.count} ${context.item(step.makes.code)}${leaves}`,
      from,
      work
    };
  });
}

function section(node: ContainerDirective, id: string, heading: string): void {
  mark(node, "section", { id });
  node.children.unshift({ type: "heading", depth: 2, children: [{ type: "text", value: heading }] });
}

// A run step's `>` quote is what the game shows at that step: its first paragraph names where, the
// ones after it are messages.
function seen(item: ListItem): void {
  const quote = item.children.find((child): child is Blockquote => child.type === "blockquote");
  if (quote === undefined) return;
  const [where, ...messages] = quote.children as BlockContent[];
  const lines: Paragraph[] = [];
  if (where?.type === "paragraph") {
    const label: Paragraph = { type: "paragraph", children: where.children };
    mark(label, "span");
    lines.push(label);
  }
  for (const message of messages) if (message.type === "paragraph") lines.push(message);
  quote.children = lines;
  mark(quote, "div", { className: ["hud"] });
}

function runList(list: List): void {
  mark(list, "ol", { className: ["steps", "run"] });
  for (const item of list.children) seen(item);
}

/**
 * The remark plugin for the machine's blocks: `:::before`, `:::opening`, `:::build` and `:::run`. It prints each block's
 * heading from the strings. In a run, a `>` quote in a step is what the game shows there.
 *
 * @param options Null makes the plugin do nothing.
 * @returns A transformer over the page's tree; a tree with none of the blocks is left as it is.
 */
export function machineDirectives(options: Record<string, never> | null) {
  return (tree: Root): void => {
    if (options === null) return;
    visit(tree, "containerDirective", (node: ContainerDirective) => {
      switch (node.name) {
        case "before":
          mark(node, "section", { id: "before", className: ["opening"] });
          node.children.unshift({ type: "heading", depth: 2, children: [{ type: "text", value: STRINGS.machinePage.before }] });
          break;
        case "opening":
          mark(node, "section", { className: ["opening"] });
          break;
        case "build":
          section(node, "build", STRINGS.machinePage.build);
          break;
        case "run":
          section(node, "run", STRINGS.machinePage.run);
          for (const child of node.children as RootContent[]) if (child.type === "list" && child.ordered === true) runList(child);
          break;
        default:
      }
    });
  };
}
