// A material's uses: the steps that take it, grouped by station.
import { escapeHtml } from "../naming.js";
import { STRINGS } from "../strings.js";
import { foldedList, useItem, type NameContext, type Use } from "./routeText.js";

/**
 * The uses of a material as one list for each station, a hand step under "By hand".
 *
 * @param uses What takes the material, in route order.
 * @param context Names the stations and the made codes.
 * @returns HTML; empty when there are no uses. A list past twelve entries folds.
 */
export function usedByStation(uses: Use[], context: NameContext): string {
  const byStation = new Map<string, Use[]>();
  for (const use of uses) {
    const key = use.station ?? "";
    const list = byStation.get(key) ?? [];
    list.push(use);
    byStation.set(key, list);
  }
  return [...byStation]
    .map(([station, list]) => {
      const title = station === "" ? STRINGS.part.hand : context.name(station);
      return `<p class="station">${escapeHtml(title)}</p>${foldedList(list.map((use) => useItem(use, context)))}`;
    })
    .join("");
}
