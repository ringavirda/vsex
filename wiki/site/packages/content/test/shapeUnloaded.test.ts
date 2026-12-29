import { describe, expect, it } from "vitest";

import { unloadedElements } from "../src/shape.js";

const shape = (...names: string[]): string => JSON.stringify({ elements: names.map((name) => ({ name })) });

describe("unloadedElements", () => {
  // Fails if Items leaves LOADED_GROUP: a lathe's held work is drawn again.
  it("leaves out the groups of held work", () => {
    expect(unloadedElements(shape("Frame", "Vices", "WorkBlank", "WorkShaped", "Items", "Stock"))).toEqual(["Frame", "Vices"]);
  });

  // Fails if the empty-result guard goes: an all-stock item would be asked to draw nothing.
  it("draws everything when nothing would be left", () => {
    expect(unloadedElements(shape("Stock"))).toEqual([]);
  });

  // Fails if `Work` alone matches: a group named Workbench would vanish.
  it("keeps a group whose name only starts like one", () => {
    expect(unloadedElements(shape("Workbench", "WorkBlank"))).toEqual(["Workbench"]);
  });

  it("draws everything when no group is loaded or the text is no shape", () => {
    expect(unloadedElements(shape("Frame", "Top"))).toEqual([]);
    expect(unloadedElements("not json")).toEqual([]);
  });
});
