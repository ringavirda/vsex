// A tackle page: patterns, core boxes, cores or diagrams, one row for each
// code, each row linking to what the code is used for.
import { escapeHtml } from "../naming.js";
import { stripTurn, type RouteFile } from "../routes.js";
import { STRINGS } from "../strings.js";
import { reference, type NameContext } from "./routeText.js";

export interface TackleCode {
  // The full code, `domain:code`.
  code: string;
  name: string;
}

/**
 * The codes a step makes from one tackle code, without repeats.
 *
 * @param routes The steps.
 * @param code A full code; its turned variants count as one.
 * @returns The made codes in route order; empty when no step takes the code.
 */
export function madeFrom(routes: RouteFile, code: string): string[] {
  const wanted = stripTurn(code);
  const made = new Set<string>();
  for (const step of routes.steps) {
    if (step.takes.some((take) => stripTurn(take.code) === wanted)) made.add(step.makes.code);
  }
  return [...made];
}

/**
 * The rows of a tackle page.
 *
 * @param codes The codes the page holds, in page order.
 * @param routes The steps; null leaves every row without a target.
 * @param context Names and links the codes a row is used for.
 * @returns A `table` of name, code and what each is used for, where used things that read the same are named
 *   once; the last column is absent when no row has a target. Empty when there are no codes.
 */
export function tackleTable(codes: TackleCode[], routes: RouteFile | null, context: NameContext): string {
  if (codes.length === 0) return "";
  const targets = codes.map((entry) => (routes === null ? [] : madeFrom(routes, entry.code)));
  const used = targets.some((list) => list.length > 0);
  const head = [STRINGS.part.tackleName, STRINGS.part.tackleCode, ...(used ? [STRINGS.part.tackleUsed] : [])]
    .map((title) => `<th>${escapeHtml(title)}</th>`)
    .join("");
  const rows = codes.map((entry, index) => {
    const cells = [escapeHtml(entry.name), `<code>${escapeHtml(entry.code)}</code>`];
    if (used) cells.push([...new Set(targets[index]!.map((code) => reference(context, code)))].join(", "));
    return `<tr>${cells.map((cell) => `<td>${cell}</td>`).join("")}</tr>`;
  });
  return `<table class="tackle"><thead><tr>${head}</tr></thead><tbody>${rows.join("")}</tbody></table>`;
}
