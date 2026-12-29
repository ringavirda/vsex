// Block and item code selectors, the form `blockNumbers`, a recipe's
// ingredient and a mechanic page's `covers` all use: a full `domain:code`, a
// `*` wildcard, or the `domain:@(a|b)` alternative list whose branches are raw
// regex fragments (`refractorybricks-good-.*`). An alternative list ends at
// its balanced closing parenthesis, so a branch may hold a group of its own.

export interface SelectorAlternative {
  // The domain the alternative is anchored to; `*` matches any domain.
  domain: string;
  path: string;
  // The path is a regex fragment rather than a glob: `@(a|b)` branches may
  // carry `.` and `*` of their own.
  isRegex: boolean;
}

const OPENING = "@(";

interface Group {
  start: number;
  // The index just past the group's closing parenthesis.
  end: number;
  branches: string[];
}

// The first `@(...)` group of `path`, split on the `|` at its own nesting
// depth, or null when the path opens none or leaves one unclosed. A branch
// keeps any group nested inside it.
function firstGroup(path: string): Group | null {
  const start = path.indexOf(OPENING);
  if (start < 0) return null;

  const branches: string[] = [];
  let depth = 1;
  let from = start + OPENING.length;
  for (let at = from; at < path.length; at++) {
    const character = path[at];
    if (character === "(") depth++;
    else if (character === ")") {
      depth--;
      if (depth === 0) {
        branches.push(path.slice(from, at));
        return { start, end: at + 1, branches };
      }
    } else if (character === "|" && depth === 1) {
      branches.push(path.slice(from, at));
      from = at + 1;
    }
  }
  return null;
}

// A selector as the candidates it stands for: a plain code or a `*` wildcard
// is one glob candidate; `@(a|b)` is one regex candidate per branch, and a
// branch naming its own `domain:path` overrides the selector's domain.
export function alternatives(selector: string): SelectorAlternative[] {
  const colon = selector.indexOf(":");
  const domain = colon >= 0 ? selector.slice(0, colon) : "*";
  const path = colon >= 0 ? selector.slice(colon + 1) : selector;
  const group = firstGroup(path);
  if (group === null) {
    return [{ domain, path, isRegex: false }];
  }

  const prefix = path.slice(0, group.start);
  const suffix = path.slice(group.end);
  return group.branches.map((branch) => {
    const branchColon = branch.indexOf(":");
    return branchColon >= 0
      ? { domain: branch.slice(0, branchColon), path: branch.slice(branchColon + 1), isRegex: true }
      : { domain, path: prefix + branch + suffix, isRegex: true };
  });
}

function escapeRegex(text: string): string {
  return text.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
}

// A path pattern as a full-match regex, or null when the fragment is not a
// valid regex (a hand-written selector the game would not resolve either).
function patternOf(path: string, isRegex: boolean): RegExp | null {
  try {
    return isRegex
      ? new RegExp(`^(?:${path})$`)
      : new RegExp(`^${escapeRegex(path).replace(/\\\*/g, ".*")}$`);
  } catch {
    return null;
  }
}

interface CompiledAlternative {
  domain: string;
  literal: string | null;
  pattern: RegExp | null;
}

// Compiled once per selector text: a build asks the same dozen selectors of
// every lang key of the game install.
const compiled = new Map<string, CompiledAlternative[]>();

// Selectors with a branch that is no valid pattern, in compile order. A
// selector compiles once for a whole run, so its branch matches nothing from
// then on with no further sign; `takeSelectorWarnings` is how a build reports
// it.
const uncompilable: string[] = [];

// The selectors that failed to compile since the last call, as warning lines,
// and clears the list.
export function takeSelectorWarnings(): string[] {
  const lines = uncompilable.map((selector) => `selector branch is no valid pattern, matches nothing: "${selector}"`);
  uncompilable.length = 0;
  return lines;
}

function compile(selector: string): CompiledAlternative[] {
  const cached = compiled.get(selector);
  if (cached !== undefined) return cached;
  const parts = alternatives(selector).map(({ domain, path, isRegex }) =>
    !isRegex && !path.includes("*")
      ? { domain, literal: path, pattern: null }
      : { domain, literal: null, pattern: patternOf(path, isRegex) }
  );
  if (parts.some((part) => part.literal === null && part.pattern === null)) uncompilable.push(selector);
  compiled.set(selector, parts);
  return parts;
}

// Whether `code`, a full `domain:code`, is one of the blocks `selector` names.
export function matchesSelector(selector: string, code: string): boolean {
  const colon = code.indexOf(":");
  const domain = colon >= 0 ? code.slice(0, colon) : "game";
  const path = colon >= 0 ? code.slice(colon + 1) : code;
  return compile(selector).some(
    (alternative) =>
      (alternative.domain === "*" || alternative.domain === domain) &&
      (alternative.literal !== null ? alternative.literal === path : (alternative.pattern?.test(path) ?? false))
  );
}

// Whether the selector can name a block of the game's own domain.
export function namesVanilla(selector: string): boolean {
  return alternatives(selector).some(({ domain }) => domain === "*" || domain === "game");
}

// Whether the selector names exactly one code: no alternatives and no `*`.
export function isExactSelector(selector: string): boolean {
  const parts = alternatives(selector);
  const only = parts[0];
  return parts.length === 1 && only !== undefined && !only.isRegex && !only.path.includes("*");
}

// The block the framework fills a structure's spare cells with, whichever
// domain declares it: the game places it, a reader never does.
const FILLER = "structurefiller";

// The game's own placeholder for a cell a multiblock reserves: the block it
// puts there itself, in the cells the machine claims around its anchor.
const MONOLITHIC = "multiblock-monolithic-";

// Whether one alternative stands for a cell no reader places.
function isEmptyAlternative({ domain, path, isRegex }: SelectorAlternative): boolean {
  if (path === FILLER) return true;
  if (domain !== "*" && domain !== "game") return false;
  if (path === "air" || path.startsWith(MONOLITHIC)) return true;
  if (!isRegex && !path.includes("*")) return false;
  return patternOf(path, isRegex)?.test("air") ?? false;
}

// The cells no reader places: `air`, a `multiblock-monolithic-*` placeholder,
// a pattern that admits `air`, or the framework's structure filler.
export function isEmptySpace(selector: string): boolean {
  return alternatives(selector).some(isEmptyAlternative);
}

// The alternatives of a selector in two lists: the ones standing for empty
// space and the blocks a reader could put there. An `@(air|coalpile)` cell
// has both, which is how a legend row tells the two apart.
export function splitEmptySpace(selector: string): {
  empty: SelectorAlternative[];
  blocks: SelectorAlternative[];
} {
  const parts = alternatives(selector);
  return {
    empty: parts.filter(isEmptyAlternative),
    blocks: parts.filter((part) => !isEmptyAlternative(part))
  };
}

// Whether the selector names a cell the build reserves and keeps clear: the
// framework's own filler, or the game's multiblock placeholder. Such a cell
// is not air a reader may fill.
export function isFillerSelector(selector: string): boolean {
  return alternatives(selector).some(({ path }) => path === FILLER || path.startsWith(MONOLITHIC));
}
