import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { takesList } from "../src/kinds/routeText.js";
import { choiceName, isChoice, nameForCode, type RenderContext } from "../src/naming.js";
import { parseRoutes, type RouteStep } from "../src/routes.js";

const context = { name: (code: string): string => code.slice(code.indexOf(":") + 1), href: () => undefined, pic: () => undefined };

const step = (extra: Partial<RouteStep>): RouteStep => ({
  id: "a",
  makes: { code: "iiex:shaft", count: 1 },
  takes: [{ code: "iiex:blank", count: 1 }],
  mode: "hand",
  ...extra
});

describe("a step's work in a takes list", () => {
  // Fails if the jobs of a step run together in one comma list, so a tool cannot be told from the amount before it.
  it("sets each job off by a semicolon", () => {
    const html = takesList(
      [step({ work: [{ tool: "game:file-*", hits: 4 }, { tool: "game:brace-*", seconds: 4 }, { tool: "game:file-*", hits: 2 }] })],
      context
    );
    expect(html).toContain("file-*, 4&nbsp;hits; brace-*, 4&nbsp;s; file-*, 2&nbsp;hits");
  });

  // Fails if a tool the step keeps and works with is named again after the takes that already name it.
  it("does not repeat a kept tool that does all the work", () => {
    const html = takesList(
      [step({ takes: [{ code: "iiex:blank", count: 1 }, { code: "game:hammer-*", count: 1, kept: true }], work: [{ tool: "game:hammer-*", hits: 2 }] })],
      context
    );
    expect(html).toContain("hammer-* (kept). 2&nbsp;hits");
    expect(html.match(/hammer-\*/g)).toHaveLength(1);
  });

  // Fails if a tool is dropped from a step whose jobs use several tools, or one that is not kept.
  it("keeps the tool of a job when the step has more than one, or the tool is not kept", () => {
    const two = takesList(
      [step({ takes: [{ code: "game:hammer-*", count: 1, kept: true }], work: [{ tool: "game:hammer-*", hits: 2 }, { tool: "game:file-*", hits: 1 }] })],
      context
    );
    expect(two).toContain("hammer-*, 2&nbsp;hits; file-*, 1&nbsp;hit");
    const loose = takesList([step({ work: [{ tool: "game:hammer-*", hits: 2 }] })], context);
    expect(loose).toContain("hammer-*, 2&nbsp;hits");
  });

  // Fails if a heat with no work before it opens a sentence of its own, or one after work loses its place.
  it("runs a heat with no work on after the takes", () => {
    expect(takesList([step({ heat: 1300 })], context)).toContain("blank, at 1300 C or hotter</li>");
    expect(takesList([step({ heat: 1300, work: [{ tool: "game:file-*", hits: 2 }] })], context)).toContain("blank. file-*, 2&nbsp;hits; at 1300 C or hotter</li>");
  });
});

describe("the lines of the blast furnace hearth", () => {
  const real = parseRoutes(readFileSync(new URL("../../../../pages/iiex/_generated/routes.json", import.meta.url), "utf8"));
  const hearth = real.steps.filter((entry) => entry.makes.code === "iiex:furnace-coldblasthearth-n");
  const colours = ["black", "brown", "cream", "gray", "orange", "red", "tan"];
  const lang = new Map<string, string>([
    ...[1, 2, 3].flatMap((tier): [string, string][] => [
      [`game:refractorybrick-fired-tier${tier}`, `Refractory brick (Tier ${tier})`],
      [`game:refractorybricks-good-tier${tier}`, `Refractory bricks (Tier ${tier})`]
    ]),
    ...colours.flatMap((colour): [string, string][] => [
      [`game:burnedbrick-${colour}`, `${colour.charAt(0).toUpperCase()}${colour.slice(1)} brick`],
      [`game:brickcourse-four-running-${colour}`, `Large ${colour} bricks (running bond)`]
    ]),
    ["game:claybricks-good-fire", "Fireclay bricks"],
    ["iiex:riveted-tuyere", "Riveted tuyere"],
    ["iiex:cast-tuyere", "Tuyere casting"]
  ]);
  const plain = (code: string): string =>
    lang.get(code) ?? (code.startsWith("*:pipe-") ? `${code.includes("-cast-") ? "Cast" : "Riveted"} pipe passthrough (straight)` : code.slice(code.indexOf(":") + 1));
  const named = { ...context, name: (code: string): string => (isChoice(code) ? choiceName(code, plain) : plain(code)) };

  // Fails if a choice of codes is printed as written, keeps a tier or colour it offers a choice of, or two things
  // under one choice read as one.
  it("names every choice in words", () => {
    const html = takesList([hearth[0]!], named);
    expect(html).not.toMatch(/[|@]/);
    expect(html).toContain("134 Refractory brick, ");
    expect(html).toContain("58 Brick, 39 mortar, ");
    expect(html).toContain("2 Riveted tuyere or Tuyere casting, ");
    expect(html).toContain("248 Large bricks or Fireclay bricks, ");
    expect(html).toContain("2 Cast pipe passthrough or Riveted pipe passthrough, ");
  });

  // Fails if the frame recipes, one for each colour, are a line each.
  it("folds the ways that differ in colour into one line", () => {
    const html = takesList(hearth.slice(1), named);
    expect(html.match(/<li>/g)).toHaveLength(1);
    expect(html).toContain("58 Brick of one colour, 8 mortar, diagram-furnace-blast (kept)");
  });

  // Fails if ways that take different things, or different amounts, fold together.
  it("keeps ways apart that differ in more than a look", () => {
    const two = takesList([step({ takes: [{ code: "game:ingot-iron", count: 1 }] }), step({ takes: [{ code: "game:ingot-meteoriciron", count: 1 }] })], context);
    expect(two.match(/<li>/g)).toHaveLength(2);
    const counts = takesList([step({ takes: [{ code: "game:ingot-iron", count: 1 }] }), step({ takes: [{ code: "game:ingot-copper", count: 2 }] })], context);
    expect(counts.match(/<li>/g)).toHaveLength(2);
  });
});

describe("the name of a choice of codes on a page", () => {
  const gameLang = { "item-burnedbrick-black": "Black brick", "item-burnedbrick-tan": "Tan brick", "item-rope": "Rope" };
  const own = { catalogue: { domain: "iiex", families: [], lang: {}, gameLang }, foreign: new Map(), slugs: new Map(), titles: new Map(), section: "current", key: "iiex" } as unknown as RenderContext;

  // Fails if a page names a choice from its spelling.
  it("is read from the names of the codes", () => {
    expect(nameForCode(own, "@(game:burnedbrick-black|game:burnedbrick-tan)")).toEqual({ text: "Brick", slug: null });
    expect(nameForCode(own, "@(game:burnedbrick-black|game:rope)").text).toBe("Black brick or Rope");
  });
});
