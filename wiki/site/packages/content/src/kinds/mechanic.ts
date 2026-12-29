// A mechanic's page: the rule and its numbers. `:::bars` draws named values on one scale, `:::rules`
// sets a number beside each statement, and `:::why` closes the page with the links to its reasons.
import { toString as mdastToString } from "mdast-util-to-string";
import { visit } from "unist-util-visit";
import type { ContainerDirective } from "mdast-util-directive";
import type { Html, List, ListItem, Paragraph, Parent, PhrasingContent, Root, RootContent } from "mdast";
import { escapeHtml } from "../naming.js";
import { mark } from "./guide.js";

export const MECHANIC_CONTAINERS = ["bars", "rules", "why"] as const;

export interface MechanicOptions {
  // The number a name stands for, as text; null for a name that is not known.
  value(name: string): string | null;
  errors: string[];
  // The page's name, for the messages.
  page: string;
}

const EXPRESSION = /^([A-Za-z_]\w*)(?:\s+(x|\/)\s+(\d+(?:\.\d+)?))?$/;

// A value as a name, optionally times (`x`) or over (`/`) a plain number: `TubOutput / 2`.
function evaluate(text: string, options: MechanicOptions, where: string): number | null {
  const match = EXPRESSION.exec(text.trim());
  if (match?.[1] === undefined) {
    options.errors.push(`${options.page}: ${where}: "${text.trim()}" is not a value name, nor a name times or over a number`);
    return null;
  }
  const known = options.value(match[1]);
  const base = known === null ? Number.NaN : Number(known);
  if (Number.isNaN(base)) {
    options.errors.push(`${options.page}: ${where}: no value named ${match[1]}`);
    return null;
  }
  const factor = match[3] === undefined ? 1 : Number(match[3]);
  if (match[2] === "/" && factor === 0) {
    options.errors.push(`${options.page}: ${where}: "${text.trim()}" divides by zero`);
    return null;
  }
  return match[2] === "/" ? base / factor : base * factor;
}

interface Row {
  label: string;
  note: string;
  want: number;
  fills: number[];
}

function attribute(node: ContainerDirective, name: string): string {
  return node.attributes?.[name] ?? "";
}

function percent(value: number, scale: number): string {
  return `${Number((100 * value / scale).toFixed(2))}%`;
}

function number(value: number): string {
  return Number.isInteger(value) ? String(value) : String(Number(value.toFixed(1)));
}

function rowsOf(node: ContainerDirective, options: MechanicOptions): Row[] {
  const rows: Row[] = [];
  const lists = node.children.filter((child): child is List => child.type === "list");
  for (const item of lists.flatMap((list) => list.children)) {
    const cells = mdastToString(item).split("|");
    const where = `:::bars row "${(cells[0] ?? "").trim()}"`;
    if (cells.length < 3) {
      options.errors.push(`${options.page}: ${where} is not label | note | value`);
      continue;
    }
    const values = cells.slice(2).map((cell) => evaluate(cell, options, where));
    if (values.some((value) => value === null)) continue;
    const [want = 0, ...fills] = values as number[];
    rows.push({ label: (cells[0] ?? "").trim(), note: (cells[1] ?? "").trim(), want, fills });
  }
  return rows;
}

function barsHtml(node: ContainerDirective, options: MechanicOptions): string | null {
  const rows = rowsOf(node, options);
  const where = ":::bars";
  const named = attribute(node, "scale");
  const scale = named === "" ? Math.max(0, ...rows.map((row) => row.want)) : evaluate(named, options, `${where} scale`);
  if (scale === null || rows.length === 0) return null;
  if (scale <= 0) {
    options.errors.push(`${options.page}: ${where}: the scale is not above zero`);
    return null;
  }
  const marks: { at: number; label: string }[] = [];
  for (const entry of attribute(node, "marks").split(",").filter((part) => part.trim() !== "")) {
    const [name = "", ...label] = entry.split("=");
    const at = evaluate(name, options, `${where} mark`);
    if (at !== null) marks.push({ at, label: label.join("=").trim() });
  }
  const heads = attribute(node, "columns").split(",").map((head) => head.trim()).filter((head) => head !== "");
  const wide = Math.max(1, ...rows.map((row) => 1 + row.fills.length));
  const columns = Math.max(heads.length, wide);
  const ok = (value: number, row: Row): boolean => {
    if (value <= scale) return true;
    options.errors.push(`${options.page}: ${where} row "${row.label}": ${number(value)} is past the scale ${number(scale)}`);
    return false;
  };
  const lines = marks.map((mark) => `<i class="ref" style="left:${percent(mark.at, scale)}"></i>`).join("");
  const cell = (head: string | undefined, text: string): string =>
    `<span class="v">${head === undefined || head === "" ? "" : `<small>${escapeHtml(head)}</small>`}${escapeHtml(text)}</span>`;
  const body = rows.map((row) => {
    const sorted = [...row.fills].sort((a, b) => b - a);
    const tracks =
      row.fills.length === 0
        ? `<i class="fill" style="width:${percent(row.want, scale)}"></i>`
        : `<i class="want" style="width:${percent(row.want, scale)}"></i>` +
          sorted
            .map((fill, at) => {
              const tone = sorted.length === 1 ? 100 : Math.round(45 + (55 * at) / (sorted.length - 1));
              return `<i class="fill" style="width:${percent(fill, scale)};--tone:${tone}%"></i>`;
            })
            .join("");
    const shares = row.fills.map((fill) => (row.want === 0 ? "" : `${Math.round((100 * fill) / row.want)}%`));
    const cells = [number(row.want), ...shares].map((text, at) => cell(heads[at], text)).join("");
    const good = [row.want, ...row.fills].every((value) => ok(value, row));
    return good
      ? `<div class="bar"><span class="who"><b>${escapeHtml(row.label)}</b> ${escapeHtml(row.note)}</span><span class="trk">${lines}${tracks}</span>${cells}</div>`
      : "";
  });
  const ruler = marks.some((entry) => entry.label !== "")
    ? `<div class="bar marks"><span class="who"></span><span class="trk">${marks
        .map((entry) => `<i style="left:${percent(entry.at, scale)}">${escapeHtml(entry.label)}</i>`)
        .join("")}</span></div>`
    : "";
  const title = attribute(node, "title");
  const top =
    title === "" && heads.length === 0
      ? ""
      : `<div class="bar top"><span class="who">${escapeHtml(title)}</span><span class="trk"></span>${heads.map((head) => `<span class="v">${escapeHtml(head)}</span>`).join("")}</div>`;
  return `<div class="bars" style="--cols:${columns}">${ruler}${top}${body.join("")}</div>`;
}

// A number beside its statement: the item's text up to the first `|` is the number, the rest the statement.
function ruleList(list: List, options: MechanicOptions): void {
  mark(list, "dl", "rules");
  for (const item of list.children) {
    const lead = item.children[0];
    const children = lead?.type === "paragraph" ? lead.children : [];
    const at = children.findIndex((child) => child.type === "text" && child.value.includes("|"));
    const split = children[at];
    if (split?.type !== "text") {
      options.errors.push(`${options.page}: a rule in :::rules is not number | statement`);
      continue;
    }
    const bar = split.value.indexOf("|");
    const before: PhrasingContent[] = [...children.slice(0, at), { type: "text", value: split.value.slice(0, bar).trimEnd() }];
    const after: PhrasingContent[] = [{ type: "text", value: split.value.slice(bar + 1).trimStart() }, ...children.slice(at + 1)];
    const term: Paragraph = { type: "paragraph", children: before };
    const body: Paragraph = { type: "paragraph", children: after };
    mark(term, "dt");
    mark(body, "dd");
    item.children = [term, body, ...item.children.slice(1)] as ListItem["children"];
    mark(item, "div");
  }
}

/**
 * The remark plugin for a mechanic page's blocks.
 *
 * `:::bars{scale=Name columns="L/s,One" marks="Name=label" title="..."}` over a list of
 * `label | note | value | fill...` draws one bar a row on one scale. Each value is a name, optionally
 * followed by `x n` or `/ n`. A row with one value is a filled bar; with fills the first value is the
 * outline and each later one a fill inside it, shown beside the number as a share of the first. `scale`
 * defaults to the largest first value. `marks` draws a dashed line at each name, labelled.
 *
 * `:::rules` over a list of `number | statement`, and `:::why` for the closing line.
 *
 * @param options The values and where messages go; null makes the plugin do nothing.
 * @returns A transformer over the page's tree. An unknown value name, an unreadable row, a value past
 *   the scale and a rule with no `|` are errors; a bars block with an error draws nothing for the part at fault.
 */
export function mechanicDirectives(options: MechanicOptions | null) {
  return (tree: Root): void => {
    if (options === null) return;
    visit(tree, "containerDirective", (node, index, parent) => {
      if (!(MECHANIC_CONTAINERS as readonly string[]).includes(node.name) || parent === undefined || index === undefined) return;
      if (node.name === "bars") {
        const html = barsHtml(node, options);
        const replacement: Html = { type: "html", value: html ?? "" };
        (parent as Parent).children.splice(index, 1, replacement as RootContent);
        return;
      }
      if (node.name === "why") mark(node, "div", "whyline");
      else for (const list of node.children.filter((child): child is List => child.type === "list")) ruleList(list, options);
      if (node.name === "rules") mark(node, "section", "rules-block");
    });
  };
}
