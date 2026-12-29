// Everything a stage-built block takes, from the station-less step of the route export that sums its frame, its
// stages and its structure's cells.
import type { ConstructionStage } from "../catalogue.js";
import { choiceCodes, choiceShape } from "../naming.js";
import { stripTurn, type RouteStep, type RouteTake } from "../routes.js";

function takenCount(takes: readonly RouteTake[], shape: string): number {
  return takes.filter((take) => !take.kept && choiceShape(take.code) === shape).reduce((sum, take) => sum + take.count, 0);
}

/**
 * The steps that sum a block's build.
 *
 * @param steps The steps of the route export.
 * @param code The block's code; turned variants count as their plain code.
 * @param stages The block's construction stages; optional ones are not required of a step.
 * @returns The station-less steps that make the block and take all its stages take, those with the most pieces;
 *   empty for a block whose stages take nothing or that no step sums.
 */
export function wholeSteps(steps: readonly RouteStep[], code: string, stages: readonly ConstructionStage[]): RouteStep[] {
  const needed = new Map<string, number>();
  for (const stage of stages) {
    if (stage.optional === true) continue;
    for (const stack of stage.stacks) {
      const shape = choiceShape(stack.code);
      needed.set(shape, (needed.get(shape) ?? 0) + stack.quantity);
    }
  }
  if (needed.size === 0) return [];
  const covering = steps.filter(
    (step) =>
      step.station === undefined &&
      stripTurn(step.makes.code) === stripTurn(code) &&
      [...needed].every(([shape, count]) => takenCount(step.takes, shape) >= count)
  );
  const pieces = (step: RouteStep): number => step.takes.reduce((sum, take) => sum + take.count, 0);
  const most = Math.max(...covering.map(pieces));
  return covering.filter((step) => pieces(step) === most);
}

/**
 * What a block takes in all.
 *
 * @param code The block's code, turned variants as their plain code.
 * @param whole The summing step of each block of the page, by plain code.
 * @returns The takes of the block's step, a take of another block of `whole` expanded into what that block takes, and
 *   takes that differ only in colour, wood, metal or tier as one with a choice for its code. Kept tools come last,
 *   once each, with the most any one step holds at once; empty for a code `whole` lacks.
 */
export function wholeTakes(code: string, whole: ReadonlyMap<string, RouteStep>): RouteTake[] {
  const found = new Map<string, { take: RouteTake; codes: string[] }>();
  const add = (made: string, times: number, within: ReadonlySet<string>): void => {
    for (const take of whole.get(made)?.takes ?? []) {
      const part = stripTurn(take.code);
      if (!take.kept && whole.has(part) && !within.has(part)) {
        add(part, times * take.count, new Set([...within, part]));
        continue;
      }
      const key = JSON.stringify([choiceShape(take.code), take.kept === true, take.unit]);
      const count = take.kept ? take.count : times * take.count;
      const seen = found.get(key);
      if (seen === undefined) found.set(key, { take: { ...take, count }, codes: [take.code] });
      else {
        seen.take.count = take.kept ? Math.max(seen.take.count, take.count) : seen.take.count + count;
        seen.codes.push(take.code);
      }
    }
  };
  add(code, 1, new Set([code]));
  const takes = [...found.values()].map(({ take, codes }) => {
    const apart = [...new Set(codes)];
    return apart.length < 2 ? take : { ...take, code: `@(${[...new Set(apart.flatMap(choiceCodes))].join("|")})` };
  });
  return [...takes.filter((take) => !take.kept), ...takes.filter((take) => take.kept)];
}

/**
 * Whether a block's sum takes only what one of its frames takes over what its later stages take; the first stage is
 * what the placed frame stands at.
 *
 * @param whole The summing step.
 * @param stages The block's construction stages; optional ones are not counted.
 * @param frames The steps that make the block as it is set down.
 * @returns True when what is left of the sum, kept tools aside, is what a frame takes, codes that differ only in colour,
 *   wood, metal or tier being one.
 */
export function addsOnlyFrame(whole: RouteStep, stages: readonly ConstructionStage[], frames: readonly RouteStep[]): boolean {
  const left = new Map<string, number>();
  const add = (code: string, count: number): void => {
    const shape = choiceShape(code);
    left.set(shape, (left.get(shape) ?? 0) + count);
  };
  for (const take of whole.takes) if (!take.kept) add(take.code, take.count);
  for (const stage of stages.slice(1)) if (stage.optional !== true) for (const stack of stage.stacks) add(stack.code, -stack.quantity);
  return frames.some((frame) => {
    const shapes = new Set([...left.keys(), ...frame.takes.filter((take) => !take.kept).map((take) => choiceShape(take.code))]);
    return [...shapes].every((shape) => (left.get(shape) ?? 0) === takenCount(frame.takes, shape));
  });
}
