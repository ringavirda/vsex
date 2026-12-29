// The shaft keys of a still picture. A shaft shape carries each lap joint's key as a group `Key<X>` beside the
// joint group `Joint<X>` or `End<X>Joint`; the game draws it only once a key is fitted to that joint (a shaft
// cell with nothing fitted draws the joints alone), and the key stands in the keyway the mating lip completes,
// so a picture that draws it shows a cube hanging in the air. A picture with no key fitted leaves those
// groups out.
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

function holdsKey(nodes: Node[]): boolean {
  const names = new Set(nodes.map(nameOf));
  return nodes.some((node) => isFittedKey(nameOf(node), names) || holdsKey(nodesOf(node.children)));
}

function collect(nodes: Node[], prefix: string, out: string[]): void {
  const names = new Set(nodes.map(nameOf));
  for (const node of nodes) {
    const name = nameOf(node);
    if (isFittedKey(name, names)) continue;
    const at = `${prefix}${name}`;
    const children = nodesOf(node.children);
    if (holdsKey(children)) {
      out.push(at);
      collect(children, `${at}/`, out);
    } else {
      out.push(`${at}/*`);
    }
  }
}

/**
 * The `selectiveElements` patterns that draw a shape without the keys of its lap joints.
 *
 * @param content The text of the shape JSON.
 * @returns The patterns, in file order; empty when the shape has no fitted-key group or the text is not a
 *   shape, and then every element is drawn.
 */
export function unkeyedElements(content: string): string[] {
  let elements: unknown;
  try {
    elements = (JSON.parse(content) as { elements?: unknown }).elements;
  } catch {
    return [];
  }
  const roots = nodesOf(elements);
  if (!holdsKey(roots)) return [];
  const out: string[] = [];
  collect(roots, "", out);
  return out;
}

/**
 * The patterns that draw a blocktype's shape without the keys of its lap joints.
 *
 * @param definitionFile Absolute path of the blocktype JSON; the shape is read from the `assets` folder of the
 *   mod that holds it.
 * @param variant The full variant code drawn, or null for the tool's own choice of the first entry.
 * @returns The patterns of {@link unkeyedElements}; empty when the shape is not found, is of another domain's
 *   mod, or carries no fitted key.
 */
export async function unkeyedBlockElements(definitionFile: string, variant: string | null): Promise<string[]> {
  const modDir = modDirOf(definitionFile);
  if (modDir === null) return [];
  try {
    const definition: Record<string, unknown> = JSON5.parse(await readFile(definitionFile, "utf8"));
    const byType = Object.entries((definition["shapeByType"] ?? definition["shapebytype"] ?? {}) as Record<string, unknown>);
    const code = variant === null ? "*" : domainOf(variant).bare;
    const picked = code.includes("*") ? byType[0] : byType.find(([selector]) => matchesSelector(selector, code));
    const base = ((picked === undefined ? definition["shape"] : picked[1]) as { base?: unknown } | null)?.base;
    if (typeof base !== "string") return [];
    const { domain, bare } = domainOf(base);
    return unkeyedElements(await readFile(path.join(modDir, "assets", domain, "shapes", `${bare}.json`), "utf8"));
  } catch {
    return [];
  }
}
