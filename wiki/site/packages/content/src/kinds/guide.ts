// The guide: one page a step of the playthrough, in the order of the handbook's
// pages. A page's number, order and title are the handbook's own; the goals the
// pages fall under are `guide/_goals.md`; a page's hand text is
// `guide/<name>.md`, and until it is written the handbook's text stands in its
// frame.
import { readFile, readdir } from "node:fs/promises";
import path from "node:path";
import { parse as parseYaml } from "yaml";
import { toString } from "mdast-util-to-string";
import { visit } from "unist-util-visit";
import type { ContainerDirective } from "mdast-util-directive";
import type { Heading, List, ListItem, Paragraph, Parent, PhrasingContent, Root, RootContent, Table } from "mdast";
import { handbookHash, handbookHtml, type HandbookContext } from "../handbook.js";
import { escapeHtml, route } from "../naming.js";
import type { PlannedPage } from "../generate.js";
import type { GuideStage } from "../pages.js";
import type { Section } from "../sources.js";
import { STRINGS } from "../strings.js";

export const GUIDE_CONTAINERS = ["need", "have", "steps", "wrong", "good"] as const;
export const GUIDE_TEXT = ["key"] as const;

const FRONTMATTER = /^---\r?\n([\s\S]*?)\r?\n---\r?\n?/;
const STEM = /^(\d+)-(.+)$/;
const GUIDE_DIR = "guide";
const GOALS_FILE = "_goals.md";

// One handbook page: its descriptor and its source file.
export interface Descriptor {
  // The source's file name without extension: `02-diagrams`.
  stem: string;
  number: number;
  // The stem without its number: the guide page's slug tail.
  name: string;
  pageCode: string;
  title: string;
  source: string;
}

export interface Goal {
  title: string;
  // Names of the guide pages that fall under the goal, in handbook order.
  pages: string[];
  // A page's picture: the page's name to a file under the wiki's `images/`. A page with none
  // shows its number.
  pictures?: Record<string, string>;
}

export interface GuideOptions {
  errors: string[];
  // The page's name, for the messages.
  page: string;
  // The heading of `:::wrong`; the guide's own where absent.
  wrong?: string;
}

type Marked<T> = T & { data?: { hName?: string; hProperties?: Record<string, unknown> } };

export function mark<T extends Parent>(node: T, hName: string, className: string | null = null, extra: Record<string, unknown> = {}): T {
  const marked: Marked<T> = node;
  marked.data = { ...marked.data, hName, hProperties: { ...(className === null ? {} : { className: [className] }), ...extra } };
  return node;
}

function headingOf(text: string): Heading {
  return { type: "heading", depth: 2, children: [{ type: "text", value: text }] };
}

function isMsg(node: PhrasingContent | undefined): boolean {
  return node?.type === "textDirective" && node.name === "msg";
}

// A fault list: each item opens with the message the game prints, the rest of the item is its cause.
function faultList(list: Parent, options: GuideOptions): void {
  mark(list, "dl", "faults");
  for (const item of list.children as ListItem[]) {
    const first = item.children[0];
    const lead = first?.type === "paragraph" ? first : undefined;
    if (lead === undefined || !isMsg(lead.children[0])) {
      options.errors.push(`${options.page}: a fault in :::wrong does not open with :msg[key]`);
      continue;
    }
    const [message, ...cause] = lead.children;
    const term: Paragraph = { type: "paragraph", children: message === undefined ? [] : [message] };
    const body: Paragraph = { type: "paragraph", children: cause };
    const rest = item.children.slice(1);
    mark(term, "dt", "game-msg");
    mark(body, "dd");
    item.children = [term, body, ...rest] as ListItem["children"];
    mark(item, "div");
  }
}

// The things you will have: a row of tiles, each item a picture and a name.
function havePairs(list: Parent): void {
  mark(list, "div", "pair");
  for (const item of list.children as ListItem[]) {
    const first = item.children[0];
    if (first?.type === "paragraph") item.children = [...first.children, ...item.children.slice(1)] as ListItem["children"];
    mark(item, "span");
  }
}

const NEED_COLUMNS = ["Part", "How many", "Where made", "What for"];

// The things you need as tables: the part, how many, where it is made, what for; a group that needs no telling what for
// leaves the last column out. Only the first table shows its column names; a later one keeps them for a screen reader,
// and the cells of the last two columns carry theirs for a narrow screen. A `###` heading names the group of the table below it and is no heading of the
// page's contents, and a paragraph is a remark on the table above.
function needTables(node: ContainerDirective, tables: Table[], options: GuideOptions): void {
  for (const [index, table] of tables.entries()) {
    mark(table, "table", index === 0 ? "need-list" : "need-list unnamed");
    const heads = table.children[0]?.children.map((cell) => toString(cell)) ?? [];
    const named = heads.length >= NEED_COLUMNS.length - 1 && heads.every((head, column) => head === NEED_COLUMNS[column]);
    if (!named || table.children.some((row) => row.children.length !== heads.length)) {
      options.errors.push(`${options.page}: a table in :::need has the columns ${NEED_COLUMNS.join(", ")}, the last one if needed`);
    }
    for (const row of table.children.slice(1)) {
      for (const [column, cell] of row.children.entries()) {
        if (column >= 2 && cell.children.length > 0) mark(cell, "td", null, { dataLabel: heads[column] });
      }
    }
  }
  for (const child of node.children) {
    if (child.type === "heading") mark(child, "p", "need-group");
    else if (child.type === "paragraph") mark(child, "p", "need-note");
  }
}

const KEY_ICON_MOUSE = {
  left: "M8 1H5a4 4 0 0 0-4 4v4h7z",
  right: "M8 1h3a4 4 0 0 1 4 4v4H8z",
  body: "M1 10h14v6a5 5 0 0 1-5 5H6a5 5 0 0 1-5-5z"
};

function mouseHtml(side: "left" | "right", words: string): string {
  const path = (name: "left" | "right"): string =>
    `<path d="${KEY_ICON_MOUSE[name]}"${name === side ? ' class="lit"' : ""}/>`;
  return (
    `<span class="mouse ${side}" role="img" aria-label="${escapeHtml(words)}" title="${escapeHtml(words)}">` +
    `<svg viewBox="0 0 16 22" width="16" height="22" aria-hidden="true">${path("left")}${path("right")}` +
    `<path d="${KEY_ICON_MOUSE.body}"/></svg></span>`
  );
}

/**
 * The icons of a gesture: the keys joined by `+`, a mouse button drawn as a mouse with that button lit and any
 * other key as a key cap.
 *
 * @param label Key names from the strings' `guidePage.keys`, joined by `+`.
 * @returns The markup, or null when a name is not one the site names.
 */
export function keysHtml(label: string): string | null {
  const parts: string[] = [];
  for (const name of label.split("+").map((part) => part.trim())) {
    const words = STRINGS.guidePage.keys[name];
    if (words === undefined) return null;
    if (name === "leftmouse") parts.push(mouseHtml("left", words));
    else if (name === "rightmouse") parts.push(mouseHtml("right", words));
    else parts.push(`<kbd>${escapeHtml(words)}</kbd>`);
  }
  const words = label.split("+").map((name) => STRINGS.guidePage.keys[name.trim()] ?? name);
  return `<span class="keys" title="${escapeHtml(words.join(" + "))}">${parts.join('<span class="plus">+</span>')}</span>`;
}

function isKey(node: PhrasingContent | undefined): boolean {
  return node?.type === "html" && node.value.startsWith('<span class="keys"');
}

function isSide(node: RootContent): boolean {
  return node.type === "leafDirective" && (node.name === "grid" || node.name === "pic");
}

// The step's `::grid` and `::pic` leaves become one column, set where the first stood, so several stack in the
// step's side column instead of sharing a cell.
function sideColumn(item: ListItem): void {
  const first = item.children.findIndex(isSide);
  if (first < 0) return;
  const column: Parent = { type: "containerDirective", children: item.children.filter(isSide) };
  mark(column, "div", "side");
  item.children = item.children.filter((child) => !isSide(child));
  item.children.splice(first, 0, column as unknown as ListItem["children"][number]);
}

// Each step keeps its text in a paragraph, so a step's picture and icons sit in columns of their own; a paragraph of
// nothing but gestures becomes the row of icons beside its text.
function gestures(list: Parent): void {
  for (const item of list.children as ListItem[]) {
    item.spread = true;
    sideColumn(item);
    for (const child of item.children) {
      if (child.type !== "paragraph") continue;
      const real = child.children.filter((part) => !(part.type === "text" && part.value.trim() === ""));
      if (real.length > 0 && real.every(isKey)) mark(child, "p", "gesture");
    }
  }
}

function wrongHeading(node: ContainerDirective, options: GuideOptions, first: boolean): Heading[] {
  const title = node.attributes?.["title"] ?? "";
  if (first) return [headingOf(title !== "" ? title : options.wrong ?? STRINGS.guidePage.wrong)];
  return title === "" ? [] : [{ ...headingOf(title), depth: 3 }];
}

function container(node: ContainerDirective, options: GuideOptions, first: boolean): void {
  const lists = node.children.filter((child): child is List => child.type === "list");
  switch (node.name) {
    case "need":
    case "have":
      mark(node, "div", "need-col");
      if (node.name === "need") {
        const tables = node.children.filter((child): child is Table => child.type === "table");
        if (tables.length > 0) needTables(node, tables, options);
      }
      node.children.unshift(headingOf(node.name === "need" ? STRINGS.guidePage.need : STRINGS.guidePage.have));
      if (node.name === "have") for (const list of lists) havePairs(list);
      break;
    case "steps":
      mark(node, "div", "guide-steps");
      for (const list of lists) {
        mark(list, "ol", "steps", { style: `counter-reset: step ${(list.start ?? 1) - 1}` });
        gestures(list);
      }
      break;
    case "wrong":
      mark(node, "section", "wrong", options.wrong === undefined || !first ? {} : { id: "wrong" });
      node.children.unshift(...wrongHeading(node, options, first));
      for (const list of lists) faultList(list, options);
      break;
    default:
      mark(node, "section", "aside");
      node.children.unshift(headingOf(STRINGS.guidePage.good));
  }
}

// `need` and `have` standing together become the one box the page opens with, side by side, or one above the other
// where the need is a table.
function boxNeeds(parent: Parent): void {
  const kids = parent.children;
  const named = (node: RootContent | undefined, name: string): boolean =>
    node?.type === "containerDirective" && node.name === name;
  for (let at = 0; at < kids.length; at++) {
    const node = kids[at];
    if (!named(node, "need") && !named(node, "have")) continue;
    const both = named(node, "need") && named(kids[at + 1], "have");
    const members = kids.splice(at, both ? 2 : 1);
    const box: Parent = { type: "containerDirective", children: members };
    const tabled = members.some((member) => named(member, "need") && (member as Parent).children.some((child) => child.type === "table"));
    mark(box, "div", tabled ? "need tabled" : "need");
    kids.splice(at, 0, box as unknown as RootContent);
  }
}

/**
 * The remark plugin for the guide's blocks: `:::need`, `:::have`, `:::steps`, `:::wrong` and `:::good`, and the
 * gesture icons `:key[rightmouse]` and `:key[ctrl+shift]`; `ctrl` and `shift` print as the actions Sprint
 * and Sneak, whatever keys the reader has bound to them.
 * It prints each block's heading from the strings and sets the markup the block takes; a step list keeps its
 * own first number. A table in `:::need` is set as rows of a thing, how many and what for, with `###` headings as its
 * groups and paragraphs as remarks; the page lists none of those headings. A page's first `:::wrong` carries the heading (`:::wrong{title=Text}` replaces the words); a
 * later `:::wrong` carries none, or an h3 when it has a `title`.
 *
 * @param options Where messages go; null makes the plugin do nothing.
 * @returns A transformer over the page's tree. A fault in `:::wrong` that does not open with `:msg[key]` is
 *   an error, and so are a `:key` naming a key the strings do not and a table in `:::need` of other than three columns.
 */
export function guideDirectives(options: GuideOptions | null) {
  return (tree: Root): void => {
    if (options === null) return;
    visit(tree, "textDirective", (node, index, parent) => {
      if (index === undefined || parent === undefined || node.name !== "key") return;
      const label = node.children.map((child) => (child.type === "text" ? child.value : "")).join("").trim();
      const html = keysHtml(label);
      if (html === null) options.errors.push(`${options.page}: :key[${label}] names no key the site names`);
      parent.children.splice(index, 1, html === null ? { type: "text", value: label } : { type: "html", value: html });
    });
    const parents = new Set<Parent>();
    let wrongs = 0;
    visit(tree, "containerDirective", (node, _index, parent) => {
      if (!(GUIDE_CONTAINERS as readonly string[]).includes(node.name)) return;
      container(node, options, node.name !== "wrong" || wrongs++ === 0);
      if (parent !== undefined && (node.name === "need" || node.name === "have")) parents.add(parent);
    });
    for (const parent of parents) boxNeeds(parent);
  };
}

function fill(text: string, values: Record<string, number>): string {
  return text.replace(/\{(\w+)\}/g, (whole, name: string) => String(values[name] ?? whole));
}

/**
 * The links to a guide page's neighbours, below its text.
 *
 * @param pages The guide's pages in order, each with its name and title.
 * @param at Index of the page in `pages`.
 * @param href The address of the page at an index.
 * @returns The HTML to put after the page's text; empty for a guide of one page.
 */
export function guideFrame(
  pages: { name: string; title: string }[],
  at: number,
  href: (index: number) => string
): { bottom: string } {
  const side = (index: number, className: string, label: string): string => {
    const page = pages[index];
    return page === undefined
      ? ""
      : `<a${className === "" ? "" : ` class="${className}"`} href="${escapeHtml(href(index))}"><span>${escapeHtml(fill(label, { n: index + 1 }))}</span><b>${escapeHtml(page.title)}</b></a>`;
  };
  const turn = `${side(at - 1, "", STRINGS.guidePage.previous)}${side(at + 1, "next", STRINGS.guidePage.next)}`;
  return { bottom: turn === "" ? "" : `<nav class="turn">${turn}</nav>` };
}

/**
 * Groups the guide pages of a plan under their goals.
 *
 * @param planned The key's planned pages; only those of kind `guide` count, in the order given.
 * @returns A stage for each run of pages under one goal, in order; a goal that returns later is a stage of its own.
 *   Empty when the plan holds no guide page.
 */
export function guideStages(planned: PlannedPage[]): GuideStage[] {
  const stages: GuideStage[] = [];
  for (const entry of planned.filter((candidate) => candidate.kind === "guide")) {
    const goal = entry.goal ?? "";
    const last = stages[stages.length - 1];
    if (last !== undefined && last.title === goal) last.slugs.push(entry.slug);
    else stages.push({ title: goal, slugs: [entry.slug] });
  }
  return stages;
}

function parseFront(raw: string): { data: Record<string, unknown>; body: string } {
  const match = FRONTMATTER.exec(raw);
  if (match?.[1] === undefined) return { data: {}, body: raw };
  const parsed: unknown = parseYaml(match[1]);
  const data = parsed !== null && typeof parsed === "object" ? (parsed as Record<string, unknown>) : {};
  return { data, body: raw.slice(match[0].length) };
}

async function readOptional(file: string): Promise<string | null> {
  try {
    return await readFile(file, "utf8");
  } catch {
    return null;
  }
}

/**
 * Reads the handbook's pages: each descriptor of `config/handbook` with its lang title and its source file.
 *
 * @param descriptorsDir The mod's `config/handbook` folder.
 * @param handbookDir The folder of the handbook sources, `<stem>.vtml`.
 * @param lang The mod's lang file, key to text, keys without the domain.
 * @param errors Receives a message for a descriptor that does not read, one with no lang title and one with no source file.
 * @returns The descriptors in the order of their file names; empty when the folder is missing.
 */
export async function readDescriptors(
  descriptorsDir: string,
  handbookDir: string,
  lang: Record<string, string>,
  errors: string[]
): Promise<Descriptor[]> {
  let files: string[];
  try {
    files = (await readdir(descriptorsDir)).filter((file) => file.endsWith(".json")).sort();
  } catch {
    return [];
  }
  const found: Descriptor[] = [];
  for (const file of files) {
    const stem = file.slice(0, -".json".length);
    const split = STEM.exec(stem);
    const where = `handbook descriptor ${file}`;
    let data: Record<string, unknown> = {};
    try {
      data = JSON.parse(await readFile(path.join(descriptorsDir, file), "utf8")) as Record<string, unknown>;
    } catch {
      errors.push(`${where} is not JSON`);
      continue;
    }
    const pageCode = data["pageCode"];
    const titleKey = data["title"];
    if (split?.[1] === undefined || split[2] === undefined || typeof pageCode !== "string" || typeof titleKey !== "string") {
      errors.push(`${where} has no number in its name, pageCode or title`);
      continue;
    }
    const title = lang[titleKey.slice(titleKey.indexOf(":") + 1)];
    if (title === undefined) {
      errors.push(`${where}: ${titleKey} is in no lang file`);
      continue;
    }
    const source = path.join(handbookDir, `${stem}.vtml`);
    found.push({ stem, number: Number(split[1]), name: split[2], pageCode, title, source });
  }
  return found;
}

/**
 * Reads `guide/_goals.md`: the goals the guide's pages fall under.
 *
 * @param wikiDir The key's wiki folder.
 * @param descriptors The handbook's pages.
 * @param errors Receives a message for a page named twice or not in the handbook, for goals out of the handbook's
 *   order and for a picture of a page the handbook has not. A front matter `pictures` map, page name to a file
 *   under `images/`, gives the strip its pictures.
 * @returns The goals; null when the file is missing.
 */
export async function readGoals(wikiDir: string, descriptors: Descriptor[], errors: string[]): Promise<Goal[] | null> {
  const file = path.join(wikiDir, GUIDE_DIR, GOALS_FILE);
  const raw = await readOptional(file);
  if (raw === null) return null;
  const rel = `${GUIDE_DIR}/${GOALS_FILE}`;
  const front = parseFront(raw).data;
  const list = (front["goals"] ?? []) as unknown;
  const pictureMap = front["pictures"] !== null && typeof front["pictures"] === "object" ? (front["pictures"] as Record<string, unknown>) : {};
  for (const name of Object.keys(pictureMap)) {
    if (!descriptors.some((descriptor) => descriptor.name === name)) errors.push(`${rel}: pictures names ${name}, no handbook page`);
  }
  const goals: Goal[] = [];
  const seen = new Set<string>();
  let last = -1;
  for (const entry of Array.isArray(list) ? (list as unknown[]) : []) {
    const record = entry as { title?: unknown; pages?: unknown };
    if (typeof record.title !== "string" || !Array.isArray(record.pages)) {
      errors.push(`${rel}: a goal has no title and list of pages`);
      continue;
    }
    const pages: string[] = [];
    for (const name of record.pages as unknown[]) {
      const found = descriptors.find((descriptor) => descriptor.name === name);
      if (found === undefined) errors.push(`${rel}: ${String(name)} is no handbook page`);
      else if (seen.has(found.name)) errors.push(`${rel}: ${found.name} is listed twice`);
      else if (found.number < last) errors.push(`${rel}: ${found.name} is out of the handbook's order`);
      else {
        pages.push(found.name);
        seen.add(found.name);
        last = found.number;
      }
    }
    const pictures: Record<string, string> = {};
    for (const name of pages) {
      const file = pictureMap[name];
      if (typeof file === "string") pictures[name] = file;
    }
    goals.push({ title: record.title, pages, ...(Object.keys(pictures).length > 0 ? { pictures } : {}) });
  }
  return goals;
}

/**
 * Reads the `strip` of `guide/_goals.md`: which page's picture stands for each guide page on the mod's home.
 *
 * @param wikiDir The key's wiki folder.
 * @param errors Receives a message for an entry that is not a page name to a slug.
 * @returns Guide page name to the slug of the page whose picture it takes; empty when the file or the entry is missing.
 */
export async function readStrip(wikiDir: string, errors: string[]): Promise<Record<string, string>> {
  const raw = await readOptional(path.join(wikiDir, GUIDE_DIR, GOALS_FILE));
  if (raw === null) return {};
  const strip = parseFront(raw).data["strip"] as Record<string, unknown> | undefined;
  const out: Record<string, string> = {};
  for (const [name, target] of Object.entries(strip ?? {})) {
    if (typeof target === "string") out[name] = target;
    else errors.push(`${GUIDE_DIR}/${GOALS_FILE}: strip entry ${name} is not a page slug`);
  }
  return out;
}

export interface GuideSetup {
  section: Section;
  key: string;
  markdownDir: string;
  markdownRel: string;
  descriptors: Descriptor[];
  goals: Goal[];
  context: Pick<HandbookContext, "code">;
  errors: string[];
  warnings: string[];
}

/**
 * The key's guide pages.
 *
 * @param setup The handbook's pages, the goals and what names a block.
 * @returns A page for each page the goals list, in handbook order, its slug `guide/<name>`, its order its
 *   number in the guide. A page with a file `guide/<name>.md` has that text, else the handbook's, with a
 *   warning. A file that names another handbook page, or whose `read` hash is not the handbook page's now, is an
 *   error naming the guide page.
 */
export async function planGuide(setup: GuideSetup): Promise<PlannedPage[]> {
  const { descriptors, goals, errors, warnings } = setup;
  const listed = goals.flatMap((goal) => goal.pages);
  const pages = listed.flatMap((name) => descriptors.filter((descriptor) => descriptor.name === name));
  const address = (name: string): string => route(setup.section, setup.key, `${GUIDE_DIR}/${name}`);
  const handbook: HandbookContext = {
    key: (name) => STRINGS.guidePage.keys[name],
    page: (pageCode) => {
      const found = descriptors.find((descriptor) => descriptor.pageCode === pageCode);
      return found === undefined ? undefined : listed.includes(found.name) ? address(found.name) : null;
    },
    code: setup.context.code
  };
  const planned: PlannedPage[] = [];
  for (const [at, entry] of pages.entries()) {
    const slug = `${GUIDE_DIR}/${entry.name}`;
    const where = `${setup.markdownRel}/${slug}`;
    const frame = guideFrame(pages, at, (index) => address(pages[index]?.name ?? ""));
    const source = await readOptional(entry.source);
    if (source === null) {
      errors.push(`${where}: the handbook source ${entry.stem}.vtml is missing`);
      continue;
    }
    const hand = await readOptional(path.join(setup.markdownDir, GUIDE_DIR, `${entry.name}.md`));
    let body: string;
    let from: string | undefined;
    if (hand === null) {
      warnings.push(`${where}: no guide file; the handbook page ${entry.stem} is shown`);
      body = handbookHtml(source, handbook, where, errors);
    } else {
      const { data, body: text } = parseFront(hand);
      if (data["handbook"] !== entry.stem) {
        errors.push(`${where}.md: handbook: is ${String(data["handbook"])}, the page is ${entry.stem}`);
      } else if (data["read"] !== handbookHash(source)) {
        errors.push(`${where}.md: the handbook page ${entry.stem} changed since it was read (read: ${handbookHash(source)})`);
      }
      body = text;
      from = `${setup.markdownRel}/${GUIDE_DIR}/${entry.name}.md`;
    }
    const picture = goals.map((goal) => goal.pictures?.[entry.name]).find((file) => file !== undefined);
    planned.push({
      slug,
      title: entry.title,
      kind: "guide",
      order: at + 1,
      goal: goals.find((goal) => goal.pages.includes(entry.name))?.title ?? "",
      ...(picture === undefined ? {} : { picture: `images/${picture}` }),
      body: [body, frame.bottom].filter((part) => part !== "").join("\n\n"),
      directives: hand !== null,
      ...(from === undefined ? {} : { source: from })
    });
  }
  return planned;
}
