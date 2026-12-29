// The build-time checks of a live setup figure: every code resolves, every
// machine and run the drawing names is in the recording, and every number the
// drawing prints agrees with the recording's steady state.
import type { Family } from "../catalogue.js";
import { domainOf, matchesFamily } from "../naming.js";
import type { PlantPage, PlantRecording, PlantText, RecordedMachine, RecordedRun } from "./model.js";

/** A page of the run a family's block code is answered by. */
export interface PlantTarget {
  family: Family;
  /** The whole route of the family's page; a hidden family has no page. */
  route: string;
  title: string;
  hidden: boolean;
}

/**
 * What a placed block code comes to: `page` names the family's page; `hidden`
 * a family the wiki keeps no page for; `unowned` a code whose domain no key of
 * the run ships (the game's own blocks); `missing` a code of an owned domain
 * that no family matches.
 */
export type PlantLink =
  | { kind: "page"; route: string; title: string }
  | { kind: "hidden" }
  | { kind: "unowned" }
  | { kind: "missing" };

export type PlantResolver = (code: string) => PlantLink;

/**
 * Answers block codes over every key of the run. Targets are held by the
 * domain of the blocks a key ships, in the order its pages are named.
 * @param byDomain The families of each owned domain, hidden ones included.
 */
export function plantResolver(byDomain: ReadonlyMap<string, PlantTarget[]>): PlantResolver {
  return (code) => {
    const targets = byDomain.get(domainOf(code).domain);
    if (targets === undefined) return { kind: "unowned" };
    const target = targets.find((entry) => matchesFamily(code, entry.family));
    if (target === undefined) return { kind: "missing" };
    return target.hidden ? { kind: "hidden" } : { kind: "page", route: target.route, title: target.title };
  };
}

/** One number written in a text cell. */
export interface DrawnNumber {
  value: number;
  /** Digits after the decimal point as written. */
  decimals: number;
  /** Written with a leading `~`. */
  approximate: boolean;
  /** The unit right after the number, absent when none follows. */
  unit?: string;
}

const NUMBER =
  /(~\s*)?((?<![A-Za-z0-9.])-)?(\d+(?:\.\d+)?)(?:-(?=\d)(\d+(?:\.\d+)?))?(?:\s*(?:\u00b0\s*)?(l\/s(?:ec(?:onds?)?)?|atm|c|l)(?![A-Za-z0-9]))?/gi;

function drawn(text: string, negative: boolean, approximate: boolean, unit: string | undefined): DrawnNumber {
  const decimals = text.includes(".") ? text.length - text.indexOf(".") - 1 : 0;
  const value = negative ? -Number(text) : Number(text);
  return { value, decimals, approximate, ...(unit !== undefined ? { unit } : {}) };
}

/**
 * The numbers of a label in order. `a-b` between digits is two numbers; a `~`
 * marks the number after it approximate; a `-` that no letter, digit or point
 * precedes is a minus sign; a unit (l/s or l/sec, atm, C, L), after an optional
 * degree sign, right after a number belongs to it, and to both numbers of a range.
 */
export function drawnNumbers(label: string): DrawnNumber[] {
  const numbers: DrawnNumber[] = [];
  for (const match of label.matchAll(NUMBER)) {
    const [, tilde, minus, first, second, written] = match;
    const unit = written?.replace(/^(l\/s)ec.*$/i, "$1");
    const negative = minus !== undefined;
    if (second === undefined) {
      numbers.push(drawn(first!, negative, tilde !== undefined, unit));
    } else {
      numbers.push(drawn(first!, negative, tilde !== undefined, unit), drawn(second, false, false, unit));
    }
  }
  return numbers;
}

/**
 * Whether a recorded value agrees with a drawn number: within half a unit of
 * its last written digit, an approximate one within the larger of that and 10%
 * of the number.
 */
export function numberMatches(number: DrawnNumber, steady: number): boolean {
  const half = 0.5 * 10 ** -number.decimals;
  const tolerance = number.approximate ? Math.max(half, 0.1 * Math.abs(number.value)) : half;
  return Math.abs(steady - number.value) <= tolerance + 1e-9;
}

/** The outcome of checking one drawing against one recording. */
export interface PlantCheck {
  errors: string[];
  warnings: string[];
  /** The route and page title of each linked box, by box id; unlinked boxes are absent. */
  links: Record<string, { route: string; title: string }>;
}

interface Recorded {
  steady: Record<string, number | string>;
  units: Record<string, string>;
  constants: Record<string, [number, string]>;
}

function recordedOf(entry: RecordedRun | RecordedMachine): Recorded {
  return { steady: entry.steady, units: entry.units, constants: "constants" in entry ? entry.constants : {} };
}

function checkText(text: PlantText, recorded: Recorded | undefined, errors: string[]): void {
  const numbers = drawnNumbers(text.lines.join(" "));
  if (numbers.length === 0) return;
  const binding = text.binding;
  numbers.forEach((number, index) => {
    const label = `text ${text.id}: "${number.approximate ? "~" : ""}${number.value}"`;
    const name = binding?.show[index];
    if (binding === undefined || name === undefined) {
      errors.push(`${label} is bound to no recorded value`);
      return;
    }
    if (recorded === undefined) return;
    const steady = recorded.steady[name];
    const constant = recorded.constants[name];
    const value = typeof steady === "number" ? steady : constant?.[0];
    const unit = typeof steady === "number" ? recorded.units[name] : constant?.[1];
    if (value === undefined) {
      errors.push(`${label} names "${name}", which ${binding.id} records no number of`);
      return;
    }
    if (!numberMatches(number, value)) {
      errors.push(`${label} does not match ${binding.id} ${name} ${value}`);
    }
    if (number.unit !== undefined && number.unit.toLowerCase() !== (unit ?? "").toLowerCase()) {
      errors.push(`${label} is in ${number.unit}, ${binding.id} ${name} is in ${unit ?? "no unit"}`);
    }
  });
}

function checkLabel(owner: string, lines: string[], errors: string[]): void {
  for (const number of drawnNumbers(lines.join(" "))) {
    errors.push(`${owner}: "${number.approximate ? "~" : ""}${number.value}" is bound to no recorded value`);
  }
}

/**
 * The blocks a figure's setup places that its recording holds as another block.
 * @param page The page as read from a setup file.
 * @param recording The recording of the setup's name.
 * @returns One message per box or port, empty when the recording matches.
 */
export function staleBlocks(page: PlantPage, recording: PlantRecording): string[] {
  const stale: string[] = [];
  const compare = (where: string, code: string | undefined, machineId: string | undefined): void => {
    if (code === undefined || machineId === undefined) return;
    const machine = recording.machines[machineId];
    if (machine !== undefined && machine.code !== code) stale.push(`${where}: ${code} is recorded as ${machine.code}`);
  };
  for (const box of page.boxes) {
    compare(`box ${box.id}`, box.code, box.machine);
    for (const port of box.ports ?? []) compare(`box ${box.id}: port ${port.id}`, port.code, port.machine);
  }
  return stale;
}

/** Whether a figure prints or plays anything only its recording holds: a run, a bound text, a state line or a port's run. */
export function needsRecording(page: PlantPage): boolean {
  return (
    page.runs.length > 0 ||
    page.texts.length > 0 ||
    page.boxes.some((box) => (box.line?.length ?? 0) > 0 || (box.ports ?? []).some((port) => port.run !== undefined || (port.line?.length ?? 0) > 0))
  );
}

/**
 * Checks a drawn page against its recording.
 * @param page The page as read from the draw.io file.
 * @param recording The recording the figure plays.
 * @param resolve Answers a placed block code with its page.
 * @returns Every error and warning, each naming its cell, and the box links.
 */
export function checkPlant(page: PlantPage, recording: PlantRecording, resolve: PlantResolver): PlantCheck {
  const errors: string[] = [];
  const warnings: string[] = [];
  const links: PlantCheck["links"] = {};

  for (const box of page.boxes) {
    if (box.code === undefined || box.machine === undefined) {
      const missing = [box.code === undefined ? "code" : "", box.machine === undefined ? "machine" : ""];
      errors.push(`box ${box.id} has no ${missing.filter((m) => m !== "").join(" or ")}`);
    }
    if (box.code !== undefined) {
      const link = resolve(box.code);
      if (link.kind === "missing") errors.push(`box ${box.id}: code ${box.code} matches no family of its mod`);
      else if (link.kind === "hidden") warnings.push(`box ${box.id}: code ${box.code} is a hidden family and renders unlinked`);
      else if (link.kind === "page") links[box.id] = { route: link.route, title: link.title };
    }
    if (box.machine !== undefined) {
      const machine = recording.machines[box.machine];
      if (machine === undefined) errors.push(`box ${box.id}: machine ${box.machine} is not recorded`);
      else {
        if (box.code !== undefined && box.code !== machine.code) {
          errors.push(`box ${box.id}: code ${box.code} differs from recorded ${box.machine} ${machine.code}`);
        }
        for (const name of box.line ?? []) {
          if (machine.series[name] === undefined) errors.push(`box ${box.id}: line ${name} is not a series of ${box.machine}`);
        }
      }
    }
  }

  for (const box of page.boxes) {
    for (const port of box.ports ?? []) {
      const where = `box ${box.id}: port ${port.id}`;
      if (port.machine !== undefined) {
        const machine = recording.machines[port.machine];
        if (machine === undefined) errors.push(`${where}: machine ${port.machine} is not recorded`);
        else {
          if (port.code !== undefined && port.code !== machine.code) {
            errors.push(`${where}: code ${port.code} differs from recorded ${port.machine} ${machine.code}`);
          }
          for (const name of port.line ?? []) {
            if (machine.series[name] === undefined) errors.push(`${where}: line ${name} is not a series of ${port.machine}`);
          }
        }
        if (port.code !== undefined) {
          const link = resolve(port.code);
          if (link.kind === "missing") errors.push(`${where}: code ${port.code} matches no family of its mod`);
          else if (link.kind === "page") links[`${box.id}.${port.id}`] = { route: link.route, title: link.title };
        }
      }
      if (port.run !== undefined) {
        const recorded = recording.runs[port.run];
        const series = port.series ?? "flow";
        if (recorded === undefined) errors.push(`${where}: run ${port.run} is not recorded`);
        else if (recorded.series[series] === undefined) errors.push(`${where}: series ${series} is not recorded on run ${port.run}`);
      }
    }
  }

  for (const run of page.runs) {
    const recorded = run.kind === "run" ? recording.runs[run.id] : recording.machines[run.id];
    if (recorded === undefined) errors.push(`${run.kind} ${run.id} is not recorded`);
    else if (run.series !== undefined && recorded.series[run.series] === undefined) {
      errors.push(`${run.kind} ${run.id}: series ${run.series} is not recorded`);
    }
    for (const edge of run.edges) {
      if (edge.medium === undefined) errors.push(`edge ${edge.id} of ${run.kind} ${run.id} names no medium`);
      else if (run.kind === "run" && recorded !== undefined) {
        const steady = recorded.steady["medium"];
        if (typeof steady !== "string" || steady.toLowerCase() !== edge.medium.toLowerCase()) {
          errors.push(`edge ${edge.id}: medium ${edge.medium} differs from run ${run.id} ${String(steady)}`);
        }
      }
    }
  }
  if (page.pace !== undefined) {
    const units = new Set<string>();
    for (const run of page.runs) {
      const recorded = run.kind === "run" ? recording.runs[run.id] : recording.machines[run.id];
      const unit = recorded?.units[run.series ?? (run.kind === "run" ? "flow" : "vent")];
      if (unit !== undefined) units.add(unit);
    }
    for (const key of Object.keys(page.pace)) {
      if (!units.has(key)) errors.push(`pace ${key} is the unit of no drawn run's series`);
    }
  }
  for (const edge of page.decorative) {
    if (edge.unbound === true) errors.push(`edge ${edge.id} names no run or machine`);
  }

  for (const box of page.boxes) checkLabel(`box ${box.id}`, box.lines, errors);
  for (const edge of [...page.runs.flatMap((run) => run.edges), ...page.decorative]) {
    if (edge.label !== undefined) checkLabel(`edge ${edge.id}`, edge.label.lines, errors);
  }

  for (const text of page.texts) {
    const binding = text.binding;
    const entry =
      binding === undefined ? undefined : binding.kind === "run" ? recording.runs[binding.id] : recording.machines[binding.id];
    if (binding !== undefined && entry === undefined) {
      errors.push(`text ${text.id}: ${binding.kind} ${binding.id} is not recorded`);
    }
    checkText(text, entry === undefined ? undefined : recordedOf(entry), errors);
  }

  return { errors, warnings, links };
}
