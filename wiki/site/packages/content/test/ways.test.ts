import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { benchOf, waysBlock } from "../src/kinds/ways.js";
import { parseRoutes } from "../src/routes.js";

const real = parseRoutes(readFileSync(new URL("../../../../pages/iiex/_generated/routes.json", import.meta.url), "utf8"));

const context = { name: (code: string) => code, href: () => undefined, pic: () => undefined };

describe("waysBlock", () => {
  // Fails if a code with two ways lists one of them or loses its step ids, or the single list is labelled.
  it("lists each way of a code with two and no label for one item", () => {
    const block = waysBlock(real, [{ code: "iiex:anvilkey", label: "Key" }], context);
    expect(block.shown).toEqual(["anvilkey@anvil-x", "anvilkey@anvil-x-2"]);
    expect(block.codes).toEqual(["iiex:anvilkey"]);
    expect(block.html.match(/<li>/g)).toHaveLength(2);
    expect(block.html).toContain("game:ingot-iron");
    expect(block.html).toContain("game:ingot-meteoriciron");
    expect(block.html).not.toContain("<b>");
  });

  // Fails if a single item given a label is printed without it.
  it("labels a single item when asked", () => {
    const block = waysBlock(real, [{ code: "iiex:anvilkey", label: "Key" }], context, true);
    expect(block.html).toContain("<li><b>Key</b>");
  });

  // Fails if a code with no way counts when entries of one label are told apart, which leaves the facing in the labels
  // (mutant: every entry is compared).
  it("tells entries of one label apart without the facing none of them differs in", () => {
    const routes = parseRoutes(readFileSync(new URL("../../../../pages/bbm/_generated/routes.json", import.meta.url), "utf8"));
    const entries = ["black-n", "black-e", "clinker-n", "clinker-e"].map((end) => ({ code: `bbm:blower-${end}`, label: "Machine" }));
    const block = waysBlock(routes, entries, context, true);
    expect(block.html).toContain("<b>Black, Clinker</b>");
  });

  // Fails if a code with one way is listed.
  it("leaves out a code with one way", () => {
    expect(waysBlock(real, [{ code: "iiex:caststanchion", label: "Stanchion" }], context)).toEqual({ html: "", shown: [], codes: [] });
  });

  // Fails if a pour that is the only way to a thing is left out though the page has no recipe of it (mutant: `alone` is
  // not read).
  it("lists a lone way when asked", () => {
    const block = waysBlock(real, [{ code: "iiex:cast-shankladle", label: "Bowl" }], context, false, new Set(["iiex:cast-shankladle"]));
    expect(block.html).toContain("700 u iiex:hearthmetal-castiron");
    expect(block.html).toContain("iiex:casting-smallflask-n");
  });

  // Fails if codes of different ways share a label, or the labels of codes with the same ways stay apart.
  it("labels each way set and shares one between codes with the same ways", () => {
    const apart = waysBlock(
      real,
      [
        { code: "iiex:ore-beddingfloor-oak-n", label: "Bedding floor" },
        { code: "iiex:ore-beddingfloor-birch-n", label: "Bedding floor" }
      ],
      context,
      true
    );
    expect(apart.html).toContain("<b>Oak, Birch</b>");
    expect(apart.html).not.toContain("<b>Ore");
    const different = waysBlock(real, [{ code: "iiex:ore-beddingfloor-oak-n", label: "Oak floor" }, { code: "iiex:hoop", label: "Hoop" }], context);
    expect(different.html).toContain("<b>Oak floor</b>");
    expect(different.html).toContain("<b>Hoop</b>");
    const shared = waysBlock(
      real,
      [
        { code: "iiex:hoop", label: "Hoop" },
        { code: "iiex:hoop-thin", label: "Thin hoop" }
      ],
      context
    );
    expect(shared.html).not.toContain("<b>");
    expect(shared.shown).toEqual(expect.arrayContaining(["hoop@anvil-x"]));
    const mixed = waysBlock(real, [{ code: "iiex:hoop", label: "Hoop" }, { code: "iiex:hoop-thin", label: "Thin hoop" }, { code: "iiex:anvilkey", label: "Key" }], context);
    expect(mixed.html).toContain("<b>Hoop, Thin hoop</b>");
    expect(mixed.html).toContain("<b>Key</b>");
  });

  // Fails if codes whose lists differ only by one word of their own keep a list each, the word is not named as the
  // choice, or a list that differs elsewhere is folded in.
  it("folds the lists of codes that differ by one word into one that names the words", () => {
    const names = { ...context, name: (code: string) => code.replace("game:plank-", "").replace(/^./, (first) => first.toUpperCase()) };
    const block = waysBlock(
      real,
      [
        { code: "iiex:ore-beddingfloor-oak-n", label: "Oak floor" },
        { code: "iiex:ore-beddingfloor-birch-n", label: "Birch floor" },
        { code: "iiex:anvilkey", label: "Key" }
      ],
      names,
      true
    );
    expect(block.html.match(/<li><b>/g)).toHaveLength(2);
    expect(block.html).toContain("<b>Oak floor, Birch floor</b>");
    expect(block.html).toContain("10 Oak/Birch, 2");
    expect(block.html).not.toContain("10 Birch, 2");
    expect(block.shown).toHaveLength(6);
    const spaced = waysBlock(
      real,
      [
        { code: "iiex:ore-beddingfloor-oak-n", label: "Oak floor" },
        { code: "iiex:ore-beddingfloor-baldcypress-n", label: "Cypress floor" }
      ],
      { ...names, name: (code: string) => (code.endsWith("baldcypress") ? "Bald cypress" : names.name(code)) }
    );
    expect(spaced.html.match(/<li>By hand:/g)).toHaveLength(1);
    expect(spaced.html).toContain("Oak/Baldcypress");
  });

  // Fails if the turned spellings of one block are listed as separate codes.
  it("takes the turned spellings of a code as one entry", () => {
    const block = waysBlock(
      real,
      [
        { code: "iiex:mpenergy-shaft-main-ns", label: "Shaft" },
        { code: "iiex:mpenergy-shaft-main-we", label: "Shaft turned" }
      ],
      context
    );
    expect(block.html).not.toContain("Shaft turned");
    expect(block.shown.length).toBeGreaterThanOrEqual(2);
  });
});

describe("benchOf", () => {
  // Fails if the station of a code made at one is not returned.
  it("names the station of a code with one way at a station", () => {
    expect(benchOf(real, ["iiex:chargingbox"])).toBe("iiex:crafting-workbench-*");
  });

  // Fails if a code with two ways, which a list shows, is given one station.
  it("names none for a code with two ways", () => {
    expect(benchOf(real, ["iiex:anvilkey"])).toBeUndefined();
  });

  // Fails if a code with no way is counted against the codes that have one, or an empty list names a station.
  it("passes over a code with no way and names none for no codes", () => {
    expect(benchOf(real, ["iiex:nosuchcode", "iiex:chargingbox"])).toBe("iiex:crafting-workbench-*");
    expect(benchOf(real, ["iiex:nosuchcode"])).toBeUndefined();
    expect(benchOf(real, [])).toBeUndefined();
  });
});
