import { readFileSync } from "node:fs";
import JSON5 from "json5";
import { describe, expect, it } from "vitest";
import type { ConstructionStage } from "../src/catalogue.js";
import { addsOnlyFrame, wholeSteps, wholeTakes } from "../src/kinds/whole.js";
import { choiceShape } from "../src/naming.js";
import { parseRoutes, stripTurn, type RouteStep } from "../src/routes.js";

const real = parseRoutes(readFileSync(new URL("../../../../pages/iiex/_generated/routes.json", import.meta.url), "utf8"));

interface Golden {
  entityBehaviors: { name: string; properties: { stages: { requireStacks?: { code: string; quantity: number }[] }[] } }[];
}

function stages(block: string): ConstructionStage[] {
  const text = readFileSync(new URL(`../../../../../mods/iiex/assets/iiex/blocktypes/furnace/${block}.json`, import.meta.url), "utf8");
  const behaviour = JSON5.parse<Golden>(text).entityBehaviors.find((entry) => entry.name === "ExRightClickConstructable");
  return (behaviour?.properties.stages ?? []).map((stage) => ({
    stacks: (stage.requireStacks ?? []).map((stack) => ({ ...stack, code: stack.code.replace(/\{\w+\}/g, "*"), type: "item", allowedVariants: [] }))
  }));
}

describe("the woods of a timber bedding floor", () => {
  const file = readFileSync(new URL("../../../../../mods/iiex/assets/iiex/blocktypes/ore/beddingfloortimber.json", import.meta.url), "utf8");
  const woods = JSON5.parse<{ variantgroups: { code: string; states: string[] }[] }>(file).variantgroups.find((group) => group.code === "wood")!.states;
  const wall: ConstructionStage = {
    stacks: [{ code: `game:plank-@(${woods.join("|")})`, quantity: 4, type: "item", allowedVariants: [] }]
  };

  // Fails if a wood of the floor is read as another thing than the rest.
  it("are each summed by the step that takes frame and walls", () => {
    const unsummed = woods.filter((wood) => wholeSteps(real.steps, `iiex:ore-beddingfloor-${wood}-n`, [wall]).length !== 1);
    expect(unsummed).toEqual([]);
  });
});

describe("what the finished blast furnace takes", () => {
  const whole = new Map<string, RouteStep>();
  for (const block of ["coldblasthearth", "coldblasttop"]) {
    for (const step of wholeSteps(real.steps, `iiex:furnace-${block}-n`, stages(block))) whole.set(stripTurn(step.makes.code), step);
  }
  const takes = wholeTakes("iiex:furnace-coldblasthearth-n", whole);
  const anyBrick = stages("coldblasttop")[1]!.stacks[0]!.code;
  const count = (code: string): number[] => takes.filter((take) => choiceShape(take.code) === choiceShape(code)).map((take) => take.count);

  // Fails if a frame recipe is taken for the sum, or no step is.
  it("is read from the one step of each block that takes all its stages", () => {
    expect([...whole.values()].map((step) => step.takes.length)).toEqual([18, 12]);
  });

  // Fails if the top the hearth takes stays one item, or takes of one thing in several looks stay apart. The sums are
  // the laid courses' with the stage cards': refractory 96 + 38, burned 58 + 113, mortar 39 + 6. The top's 46 bricks
  // of any kind are their own choice.
  it("adds the hearth and the top up", () => {
    expect(count("game:refractorybrick-fired-*")).toEqual([134]);
    expect(count("game:burnedbrick-*")).toEqual([171]);
    expect(count(anyBrick)).toEqual([46]);
    expect(count("game:mortar")).toEqual([45]);
    expect(count("game:metalplate-iron")).toEqual([10]);
    expect(count("iiex:band")).toEqual([12]);
    expect(count("iiex:band-thin")).toEqual([3]);
    expect(count("iiex:furnace-coldblasttop-n")).toEqual([]);
  });

  // Fails if a tool is counted, listed twice or set among the materials.
  it("lists each kept tool once and last", () => {
    expect(takes.filter((take) => take.kept).map((take) => [take.code, take.count])).toEqual([
      ["iiex:diagram-furnace-blast", 1],
      ["iiex:trowel-*", 1],
      ["game:wrench-*", 1],
      ["game:hammer-*", 1]
    ]);
    expect(takes.slice(-4).every((take) => take.kept)).toBe(true);
  });

  // Fails if a step at a station, or a smaller step that happens to cover the stages, is taken for the sum.
  it("takes the station-less step with the most pieces", () => {
    const made = { code: "a:x", count: 1 };
    const steps: RouteStep[] = [
      { id: "bench", makes: made, takes: [{ code: "a:plate", count: 9 }], mode: "hand", station: "a:bench" },
      { id: "frame", makes: made, takes: [{ code: "a:plate", count: 2 }], mode: "hand" },
      { id: "all", makes: made, takes: [{ code: "a:plate", count: 5 }], mode: "hand" }
    ];
    const plate = { stacks: [{ type: "item", code: "a:plate", allowedVariants: [], quantity: 2 }] };
    expect(wholeSteps(steps, "a:x", [plate]).map((step) => step.id)).toEqual(["all"]);
  });

  // Fails if a stage the block is finished without is asked of the sum.
  it("does not ask an optional stage of the sum", () => {
    const steps: RouteStep[] = [{ id: "all", makes: { code: "a:x", count: 1 }, takes: [{ code: "a:plate", count: 2 }], mode: "hand" }];
    const plate = { stacks: [{ type: "item", code: "a:plate", allowedVariants: [], quantity: 2 }] };
    const candle = { stacks: [{ type: "item", code: "a:candle", allowedVariants: [], quantity: 1 }], optional: true };
    expect(wholeSteps(steps, "a:x", [plate, candle])).toHaveLength(1);
    expect(wholeSteps(steps, "a:x", [plate, { ...candle, optional: false }])).toEqual([]);
  });
});

describe("what a finished block of any wood takes", () => {
  const golden = readFileSync(new URL("../../../../../mods/iiex/assets/iiex/blocktypes/ore/beddingfloortimber.json", import.meta.url), "utf8");
  const behaviour = JSON5.parse<Golden>(golden).entityBehaviors.find((entry) => entry.name === "ExRightClickConstructable");
  const built: ConstructionStage[] = (behaviour?.properties.stages ?? []).map((stage) => ({
    stacks: (stage.requireStacks ?? []).map((stack) => ({ ...stack, code: stack.code.replace(/\{\w+\}/g, "*"), type: "item", allowedVariants: [] }))
  }));

  // Fails if a wood is told apart from the `*` of the stage, so no step covers the stages.
  it("finds the timber bedding floor's sum", () => {
    expect(wholeSteps(real.steps, "iiex:ore-beddingfloor-oak-n", built).map((step) => step.id)).toEqual(["ore-beddingfloor-oak-n"]);
  });
});

describe("a tool two are held of", () => {
  // Fails if a sum holds every kept tool once whatever a step holds, or adds the steps' tools up.
  it("is listed with the most one step holds", () => {
    const step = (made: string, held: number, ...more: RouteStep["takes"]): [string, RouteStep] => [
      made,
      { id: made, makes: { code: made, count: 1 }, takes: [{ code: "a:hammer", count: held, kept: true }, ...more], mode: "hand" }
    ];
    const whole = new Map([step("a:x", 1, { code: "a:y", count: 3 }), step("a:y", 2)]);
    expect(wholeTakes("a:x", whole)).toEqual([{ code: "a:hammer", count: 2, kept: true }]);
  });
});

describe("addsOnlyFrame", () => {
  const made = (takes: [string, number, boolean?][]): RouteStep => ({
    id: "a",
    makes: { code: "x:a", count: 1 },
    mode: "hand",
    takes: takes.map(([code, count, kept]) => ({ code, count, ...(kept === true ? { kept } : {}) }))
  });
  const built: ConstructionStage[] = [
    { stacks: [{ type: "item", code: "x:bolt", quantity: 2, allowedVariants: [] }] },
    { stacks: [{ type: "item", code: "x:brick-*", quantity: 4, allowedVariants: [] }] },
    { optional: true, stacks: [{ type: "item", code: "x:candle", quantity: 3, allowedVariants: [] }] }
  ];
  const whole = made([["x:brick-black", 7], ["x:bolt", 2], ["x:hammer", 1, true]]);

  // Fails if the later stages or the kept tools are not set aside, the first stage is, an optional stage is counted, or any one frame does not do.
  it("holds where a frame takes the rest", () => {
    expect(addsOnlyFrame(whole, built, [made([["x:bolt", 9]]), made([["x:brick-black", 3], ["x:bolt", 2], ["x:saw", 1, true]])])).toBe(true);
  });

  // Fails if a sum with more or less than the frame, or with no frame, passes.
  it("fails where the rest is not a frame", () => {
    expect(addsOnlyFrame(whole, built, [made([["x:brick-black", 3]])])).toBe(false);
    expect(addsOnlyFrame(whole, built, [made([["x:brick-black", 3], ["x:bolt", 2], ["x:nut", 1]])])).toBe(false);
    expect(addsOnlyFrame(whole, built, [])).toBe(false);
  });
});

describe("the bricks of the blowing machine's bed", () => {
  const routes = parseRoutes(readFileSync(new URL("../../../../pages/bbm/_generated/routes.json", import.meta.url), "utf8"));
  const text = readFileSync(new URL("../../../../../lib/samples/BaggeBlower/assets/bbm/blocktypes/blower.json", import.meta.url), "utf8");
  const golden = JSON5.parse<Golden & { variantgroups: { code: string; states: string[] }[] }>(text);
  const behaviour = golden.entityBehaviors.find((entry) => entry.name === "ExRightClickConstructable");
  const built: ConstructionStage[] = (behaviour?.properties.stages ?? []).map((stage) => ({
    stacks: (stage.requireStacks ?? []).map((stack) => ({ ...stack, code: stack.code.replace(/\{\w+\}/g, "*"), type: "item", allowedVariants: [] }))
  }));

  // Fails if a brick of the bed is read as another thing than the rest (mutant: clinker is no colour).
  it("are each summed by the step that takes bed and stages", () => {
    const bricks = golden.variantgroups.find((group) => group.code === "brick")!.states;
    const unsummed = bricks.filter((brick) => wholeSteps(routes.steps, `bbm:blower-${brick}-n`, built).length !== 1);
    expect(unsummed).toEqual([]);
  });
});
