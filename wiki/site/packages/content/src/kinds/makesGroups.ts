import { matchesFamily, type RenderContext } from "../naming.js";
import { matchesSelector } from "../selectors.js";
import type { Family } from "../catalogue.js";
import type { RouteStep } from "../routes.js";

/** A page of the key's page table, as much of it as grouping reads. */
export interface GroupPage {
  title: string;
  /** Set for a machine or station page. */
  thing: boolean;
  families: Family[];
}

/**
 * Names the group a made code's row folds under in "What it makes": the one machine or station whose page holds it
 * or takes it, directly or through further steps, else the title of the code's own page.
 *
 * @param steps Every step of the key.
 * @param pages The key's pages.
 * @param context Names a code no page holds.
 * @returns The group's title for a made code.
 */
export function makesGroups(steps: RouteStep[], pages: GroupPage[], context: RenderContext): (code: string) => string {
  const takers = new Map<string, string[]>();
  for (const step of steps) {
    for (const take of step.takes) {
      const made = takers.get(take.code);
      if (made === undefined) takers.set(take.code, [step.makes.code]);
      else made.push(step.makes.code);
    }
  }
  const pageOf = (code: string): GroupPage | undefined => {
    const family = context.catalogue.families.find((entry) => matchesFamily(code, entry));
    return family === undefined ? undefined : pages.find((page) => page.families.includes(family));
  };
  return (code) => {
    const things = new Set<string>();
    const seen = new Set<string>([code]);
    const queue = [code];
    for (let at = 0; at < queue.length && things.size < 2; at++) {
      const current = queue[at]!;
      const page = pageOf(current);
      if (page?.thing === true) {
        things.add(page.title);
        continue;
      }
      for (const [taken, made] of takers) {
        if (!matchesSelector(taken, current) && !matchesSelector(current, taken)) continue;
        for (const next of made) {
          if (seen.has(next)) continue;
          seen.add(next);
          queue.push(next);
        }
      }
    }
    const [only] = things;
    return things.size === 1 ? only! : (pageOf(code)?.title ?? code);
  };
}
