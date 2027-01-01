// The parts of a shaft's lap joints a still picture leaves out. A shaft shape carries every state of an end side by
// side and the game draws one of them. The key, `Key<X>` beside the joint group `Joint<X>` or `End<X>Joint`, is drawn
// once it is fitted, and stands in the keyway the mating lip completes, so a picture that draws it shows a cube hanging
// in the air. Of the two lip halves, `<port>LipN` and `<port>LipS`, the game draws one, and both together make a plain
// bar. `Flush<X>` and `Barrel<X>` are the end and the barrel against a machine's flush port.
import { readFile } from "node:fs/promises";
import path from "node:path";
import JSON5 from "json5";
import { modDirOf } from "./cache.js";
import { domainOf } from "./naming.js";
import { matchesSelector } from "./selectors.js";

interface Node {
  name?: unknown;
  children?: unknown;
}

const KEY_GROUP = /^Key([A-Z]+)$/;
const LIP_GROUP = /^((End|Port|Coupling)([NESW]))Lip([NS])$/;
const FLUSH_GROUP = /^(?:Flush|Barrel)([NS]|NS)$/;

function nodesOf(value: unknown): Node[] {
  return Array.isArray(value) ? (value as Node[]) : [];
}

function nameOf(node: Node): string {
  return typeof node.name === "string" ? node.name : "";
}

function isFittedKey(name: string, siblings: Set<string>): boolean {
  const end = KEY_GROUP.exec(name)?.[1];
  return end !== undefined && (siblings.has(`Joint${end}`) || siblings.has(`End${end}Joint`));
}

// Whether the lip half on this end is LipN: the game gives LipN to an end looking south, east or down. A shaft's own
// `EndN` is its south end; a machine's `PortN` or `CouplingN` looks north. A `rotateX` of 90 needs no case: it turns the
// south end down.
function showsLipN(kind: string, letter: string, turn: number): boolean {
  const quarter = ["S", "E", "N", "W"].indexOf(letter) + (kind === "End" && "NS".includes(letter) ? 2 : 0);
  const side = (quarter + Math.round(turn / 90) + 8) % 4;
  return side === 0 || side === 1;
}

function isHiddenLip(name: string, siblings: Set<string>, turn: number): boolean {
  const [, port, kind, letter, half] = LIP_GROUP.exec(name) ?? [];
  if (port === undefined || kind === undefined || letter === undefined) return false;
  if (!siblings.has(`${port}LipN`) || !siblings.has(`${port}LipS`)) return false;
  return (half === "N") !== showsLipN(kind, letter, turn);
}

function isFlushState(name: string, siblings: Set<string>): boolean {
  return FLUSH_GROUP.test(name) && (siblings.has("EndNLipN") || siblings.has("EndSLipN"));
}

function isLeftOut(name: string, siblings: Set<string>, turn: number): boolean {
  return isFittedKey(name, siblings) || isHiddenLip(name, siblings, turn) || isFlushState(name, siblings);
}

function holdsLeftOut(nodes: Node[], turn: number): boolean {
  const names = new Set(nodes.map(nameOf));
  return nodes.some((node) => isLeftOut(nameOf(node), names, turn) || holdsLeftOut(nodesOf(node.children), turn));
}

function collect(nodes: Node[], prefix: string, turn: number, out: string[]): void {
  const names = new Set(nodes.map(nameOf));
  for (const node of nodes) {
    const name = nameOf(node);
    if (isLeftOut(name, names, turn)) continue;
    const at = `${prefix}${name}`;
    const children = nodesOf(node.children);
    if (holdsLeftOut(children, turn)) {
      out.push(at);
      collect(children, `${at}/`, turn, out);
    } else {
      out.push(`${at}/*`);
    }
  }
}

/**
 * The `selectiveElements` patterns that draw a shape as a shaft end stands with no key fitted.
 *
 * @param content The text of the shape JSON.
 * @param turn The shape's `rotateY` in degrees, which picks the lip half of each end; none when left out.
 * @returns The patterns, in file order; empty when the shape has no such group or the text is not a
 *   shape, and then every element is drawn.
 */
export function unkeyedElements(content: string, turn = 0): string[] {
  let elements: unknown;
  try {
    elements = (JSON.parse(content) as { elements?: unknown }).elements;
  } catch {
    return [];
  }
  const roots = nodesOf(elements);
  if (!holdsLeftOut(roots, turn)) return [];
  const out: string[] = [];
  collect(roots, "", turn, out);
  return out;
}

/**
 * The patterns that draw a blocktype's shape with its lap joints as they stand unkeyed.
 *
 * @param definitionFile Absolute path of the blocktype JSON; the shape is read from the `assets` folder of the
 *   mod that holds it.
 * @param variant The full variant code drawn, or null for the tool's own choice of the first entry.
 * @returns The patterns of {@link unkeyedElements}; empty when the shape is not found, is of another domain's
 *   mod, or has no such joint.
 */
export async function unkeyedBlockElements(definitionFile: string, variant: string | null): Promise<string[]> {
  const modDir = modDirOf(definitionFile);
  if (modDir === null) return [];
  try {
    const definition: Record<string, unknown> = JSON5.parse(await readFile(definitionFile, "utf8"));
    const byType = Object.entries((definition["shapeByType"] ?? definition["shapebytype"] ?? {}) as Record<string, unknown>);
    const code = variant === null ? "*" : domainOf(variant).bare;
    const picked = code.includes("*") ? byType[0] : byType.find(([selector]) => matchesSelector(selector, code));
    const entry = (picked === undefined ? definition["shape"] : picked[1]) as { base?: unknown; rotateY?: unknown } | null;
    const base = entry?.base;
    if (typeof base !== "string") return [];
    const { domain, bare } = domainOf(base);
    return unkeyedElements(await readFile(path.join(modDir, "assets", domain, "shapes", `${bare}.json`), "utf8"), Number(entry?.rotateY ?? 0));
  } catch {
    return [];
  }
}
