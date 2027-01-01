import { describe, expect, it } from "vitest";
import type { ControlInfo, DocBox, Upgrade } from "./api";
import type { Composed, Doc } from "./api";
import {
  chosenQuery,
  composedBoxes,
  effectiveState,
  groundAxes,
  hatched,
  goneFrom,
  ownBox,
  hiddenBy,
  keyStep,
  nestedHidden,
  nextBox,
  rawBoxes,
  rectangle,
  resized,
  stateQuery,
  withForm,
  barred,
  builtStages,
  reached,
  withUpgrade,
} from "./state";

const control = (id: string, stage: number): ControlInfo => ({
  id,
  kind: "tap",
  stage,
  words: null,
  tracked: false,
  within: null,
  form: null,
});

describe("stateQuery", () => {
  const controls = [control("irontap", 11), control("hearth", 0)];

  it("holds a control above the stage Hidden whatever was chosen", () => {
    expect(stateQuery(controls, 5, { irontap: "Shown" })).toBe(
      "irontap:Hidden,hearth:Shown",
    );
  });

  it("applies the chosen state at and below the stage", () => {
    expect(stateQuery(controls, 11, { irontap: "Open" })).toBe(
      "irontap:Open,hearth:Shown",
    );
  });
});

// Fails when a form is Shown with nothing chosen, or when choosing one leaves another form of its place Shown.
describe("withForm", () => {
  const form = (of: string, name: string, id: string): ControlInfo => ({
    ...control(id, 0),
    kind: "part",
    form: { of, name },
  });
  const hooped = form("y7", "hooped", "y7hooped");
  const banded = form("y7", "banded", "y7banded");
  const controls = [
    form("y7", "plain", "y7bare"),
    hooped,
    banded,
    form("y8", "plain", "y8bare"),
    form("y8", "hooped", "y8hooped"),
    { ...control("chimney", 0), kind: "part" },
  ];

  it("shows the plain form alone with nothing chosen", () => {
    expect(stateQuery(controls, 5, {})).toBe(
      "y7bare:Shown,y7hooped:Hidden,y7banded:Hidden,y8bare:Shown,y8hooped:Hidden,chimney:Shown",
    );
  });

  it("shows the chosen form in place of the last one and leaves the other place", () => {
    const next = withForm(controls, withForm(controls, {}, hooped), banded);
    expect(next).toEqual({
      y7bare: "Hidden",
      y7hooped: "Hidden",
      y7banded: "Shown",
    });
    expect(stateQuery(controls, 5, next)).toBe(
      "y7bare:Hidden,y7hooped:Hidden,y7banded:Shown,y8bare:Shown,y8hooped:Hidden,chimney:Shown",
    );
  });

  it("tells a box of a form not chosen as hidden", () => {
    const box = { stage: 0, until: null, control: "y7hooped" } as DocBox;
    expect(hiddenBy(box, controls, 5, {})).toBe("y7hooped Hidden");
    expect(
      hiddenBy(box, controls, 5, withForm(controls, {}, hooped)),
    ).toBeNull();
  });
});

describe("chosenQuery", () => {
  const controls = [control("irontap", 11), control("hearth", 0)];

  // Fails when a control above the stage is sent: the mesh would drop elements the game draws for it.
  it("leaves out a control the stage holds Hidden and one never chosen", () => {
    expect(chosenQuery(controls, 5, { irontap: "Hidden" })).toBe("");
    expect(chosenQuery(controls, 11, { irontap: "Hidden" })).toBe(
      "irontap:Hidden",
    );
  });
});

describe("drawn boxes", () => {
  const doc = {
    cells: [
      {
        at: [0, 1, 0],
        boxes: [
          {
            uid: "0,1,0/a",
            kind: "body",
            box: [0, 0, 0, 16, 16, 16],
            control: "irontap",
            leaf: null,
            stage: 0,
            until: null,
          },
          {
            uid: "0,1,0/b",
            kind: "control",
            box: [0, 0, 0, 4, 4, 4],
            control: "irontap",
            leaf: null,
            stage: 0,
            until: null,
          },
        ],
      },
    ],
  } as unknown as Doc;

  // Fails when the composed lists are ignored and the document's boxes are drawn: Hidden would remove nothing.
  it("draws only what the composition holds, under its list's kind", () => {
    const composed = {
      cells: [
        {
          at: [0, 1, 0],
          collision: [{ uid: "0,1,0/a", box: [0, 0, 0, 8, 8, 8], id: null }],
          selection: [],
          particle: [],
        },
      ],
    } as unknown as Composed;
    const drawn = composedBoxes(doc, composed);
    expect(drawn).toHaveLength(1);
    expect(drawn[0].kind).toBe("collision");
    expect(drawn[0].box.box).toEqual([0, 0, 0, 8, 8, 8]);
    expect(drawn[0].box.control).toBe("irontap");
  });

  // Fails when a box the game both collides with and selects is drawn twice, a selection over a collision.
  it("draws a box both lists hold at one place once, as body", () => {
    const same = [0, 0, 0, 16, 16, 16];
    const composed = {
      cells: [
        {
          at: [0, 1, 0],
          collision: [{ uid: "0,1,0/a", box: same, id: null }],
          selection: [
            { uid: "0,1,0/a", box: same, id: "hearth" },
            { uid: "0,1,0/b", box: [0, 0, 0, 4, 4, 4], id: "irontap" },
          ],
          particle: [],
        },
      ],
    } as unknown as Composed;
    expect(composedBoxes(doc, composed).map((d) => d.kind)).toEqual([
      "body",
      "selection",
    ]);
  });

  it("draws every document box under its own kind when asked for all", () => {
    expect(rawBoxes(doc).map((d) => d.kind)).toEqual(["body", "control"]);
  });
});

// Fails when a door set in another one keeps its leaves while that door is open, or loses them while it is shut.
describe("nestedHidden", () => {
  const main = { ...control("maindoor", 0), kind: "door" };
  const small = {
    ...control("smalldoor", 0),
    kind: "door",
    within: "maindoor",
  };
  const leaf = (control: string) =>
    ({
      uid: `0,0,0/${control}`,
      kind: "door",
      box: [0, 0, 0, 4, 4, 4],
      control,
      leaf: "shut",
      stage: 0,
      until: null,
    }) as DocBox;
  const doc = {
    cells: [
      {
        at: [0, 0, 0],
        boxes: [leaf("maindoor"), leaf("smalldoor")],
        doors: [],
      },
    ],
  } as unknown as Doc;

  it("hides the leaves of a door inside an open or hidden one", () => {
    expect([...nestedHidden([main, small], 0, {})]).toEqual([]);
    expect([...nestedHidden([main, small], 0, { maindoor: "Open" })]).toEqual([
      "smalldoor",
    ]);
    expect([...nestedHidden([{ ...main, stage: 3 }, small], 0, {})]).toEqual([
      "smalldoor",
    ]);
    expect(
      rawBoxes(doc, new Set(["smalldoor"])).map((d) => d.box.control),
    ).toEqual(["maindoor"]);
  });
});

// Fails when the arrow keys keep world axes: a camera looking east would still move Up toward north.
describe("hatched", () => {
  const door = (leaf: string | null) =>
    ({
      uid: "0,0,0/0",
      kind: "door",
      box: [0, 0, 0, 4, 4, 4],
      control: "tunneldoor",
      leaf,
    }) as DocBox;

  it("hatches an open or opening door box and nothing else", () => {
    expect(hatched(door("shut"))).toBe(false);
    expect(hatched(door("open"))).toBe(true);
    expect(hatched(door("opening"))).toBe(true);
    expect(hatched({ ...door("open"), kind: "body" })).toBe(false);
    expect(hatched(undefined)).toBe(false);
  });
});

describe("groundAxes", () => {
  it("points Up away from the viewer and Right to the viewer's right", () => {
    expect(groundAxes(0, -1)).toEqual({ away: [0, 0, -1], right: [1, 0, 0] });
    expect(groundAxes(0.9, 0.2)).toEqual({
      away: [1, 0, 0],
      right: [-0, 0, 1],
    });
    expect(groundAxes(-0.3, 0.8)).toEqual({
      away: [0, 0, 1],
      right: [-1, 0, 0],
    });
  });
});

// Fails when the tie at 45 degrees goes to z, or a straight-down view gives a zero step.
describe("groundAxes ties", () => {
  it("lets x win at exactly 45 degrees and looks north when straight down", () => {
    expect(groundAxes(1, -1).away).toEqual([1, 0, 0]);
    expect(groundAxes(-1, 1).away).toEqual([-1, 0, 0]);
    expect(groundAxes(0, 0).away).toEqual([0, 0, -1]);
  });
});

// Fails when an arrow ignores the camera axes or a page key leaves the y axis.
describe("keyStep", () => {
  const axes = {
    away: [1, 0, 0] as [number, number, number],
    right: [0, 0, 1] as [number, number, number],
  };
  it("follows the ground axes for arrows and y for the page keys", () => {
    expect(keyStep("ArrowUp", axes)).toEqual([1, 0, 0]);
    expect(keyStep("ArrowDown", axes)).toEqual([-1, 0, 0]);
    expect(keyStep("ArrowRight", axes)).toEqual([0, 0, 1]);
    expect(keyStep("ArrowLeft", axes)).toEqual([0, 0, -1]);
    expect(keyStep("PageUp", axes)).toEqual([0, 1, 0]);
    expect(keyStep("PageDown", axes)).toEqual([0, -1, 0]);
    expect(keyStep("a", axes)).toBeNull();
  });
});

// Fails when a face moves on the wrong side of the direction or shrink grows.
describe("resized", () => {
  it("moves the far face for a positive step and the near face for a negative one", () => {
    expect(resized([2, 2, 2, 8, 8, 8], [1, 0, 0], 3, false)).toEqual([
      2, 2, 2, 11, 8, 8,
    ]);
    expect(resized([2, 2, 2, 8, 8, 8], [0, 0, -1], 3, false)).toEqual([
      2, 2, -1, 8, 8, 8,
    ]);
    expect(resized([2, 2, 2, 8, 8, 8], [0, 1, 0], 3, true)).toEqual([
      2, 2, 2, 8, 5, 8,
    ]);
  });
});

// Fails when the walk does not wrap or starts at the wrong end with no box chosen.
describe("nextBox", () => {
  const boxes = ["c/0", "c/1", "c/2"].map((uid) => ({ uid })) as never[];
  it("wraps in both directions and starts at the ends", () => {
    expect(nextBox(boxes, "c/2", false)).toBe("c/0");
    expect(nextBox(boxes, "c/0", true)).toBe("c/2");
    expect(nextBox(boxes, null, false)).toBe("c/0");
    expect(nextBox(boxes, null, true)).toBe("c/2");
    expect(nextBox([], null, false)).toBeNull();
  });
});

// Fails when the rectangle leaves its layer or drops an edge cell.
describe("rectangle", () => {
  const doc = {
    cells: [
      [0, 0, 0],
      [1, 0, 0],
      [2, 0, 0],
      [0, 0, 1],
      [1, 0, 1],
      [1, 1, 0],
    ].map((at) => ({ at })),
  } as never;
  it("takes the cells of the layer inside both corners", () => {
    expect(rectangle(doc, [0, 0, 0], [1, 0, 1])).toEqual([
      [0, 0, 0],
      [1, 0, 0],
      [0, 0, 1],
      [1, 0, 1],
    ]);
  });
});

describe("hiddenBy", () => {
  const box = (stage: number, until: number | null) =>
    ({
      uid: "0,0,0/a",
      kind: "body",
      box: [0, 0, 0, 4, 4, 4],
      control: null,
      leaf: null,
      stage,
      until,
    }) as DocBox;

  it("names the stage a box stands from and the stage it is gone at", () => {
    expect(hiddenBy(box(2, null), [], 1, {})).toBe("stands from stage 2");
    expect(hiddenBy(box(0, 3), [], 3, {})).toBe("gone from stage 3");
    expect(hiddenBy(box(2, 4), [], 3, {})).toBeNull();
  });
});

const flue: Upgrade = {
  name: "m:flue",
  slot: "smoke",
  need: null,
  stages: [
    { name: "m:flue/mouth", index: 2 },
    { name: "m:flue/hood", index: 3 },
  ],
};
const pipe: Upgrade = {
  name: "m:pipe",
  slot: "smoke",
  need: null,
  stages: [{ name: "m:pipe/on", index: 4 }],
};
const cap: Upgrade = {
  name: "m:cap",
  slot: "top",
  need: "m:flue",
  stages: [{ name: "m:cap/on", index: 5 }],
};
const upgrades = [flue, pipe, cap];

describe("upgrades", () => {
  it("builds each refit up to its stage and nothing of the others", () => {
    const built = builtStages(upgrades, { "m:pipe": "m:pipe/on" }, 1);
    expect([0, 1, 2, 3, 4, 5].filter((i) => reached(built, i))).toEqual([
      0, 1, 4,
    ]);
    const hood = builtStages(upgrades, { "m:flue": "m:flue/hood" }, 1);
    expect([0, 1, 2, 3, 4, 5].filter((i) => reached(hood, i))).toEqual([
      0, 1, 2, 3,
    ]);
    expect(builtStages(upgrades, {}, 1)).toBe(1);
  });

  it("holds one refit a slot and drops one whose need goes", () => {
    const both = withUpgrade(
      upgrades,
      { "m:flue": "m:flue/hood" },
      cap,
      "m:cap/on",
    );
    expect(Object.keys(both)).toEqual(["m:flue", "m:cap"]);
    expect(withUpgrade(upgrades, both, pipe, "m:pipe/on")).toEqual({
      "m:pipe": "m:pipe/on",
    });
    expect(withUpgrade(upgrades, both, flue, "m:flue/mouth")).toEqual({
      "m:flue": "m:flue/mouth",
    });
    expect(withUpgrade(upgrades, both, cap, null)).toEqual({
      "m:flue": "m:flue/hood",
    });
    expect(withUpgrade(upgrades, both, flue, null)).toEqual({});
    expect(barred(upgrades, {}, cap)).toBe("needs m:flue complete");
    expect(barred(upgrades, { "m:flue": "m:flue/mouth" }, cap)).toBe(
      "needs m:flue complete",
    );
  });

  // Fails when a stage of a refit is given by its number, or a control of one stands with the base alone.
  it("names the refit stage a box or its control stands from", () => {
    const names = ["a", "b", "m:flue/mouth", "m:flue/hood"];
    const top = control("top", 3);
    const box = { stage: 2, until: null, control: "top" } as DocBox;
    const mouth = builtStages(upgrades, { "m:flue": "m:flue/mouth" }, 1);
    const hood = builtStages(upgrades, { "m:flue": "m:flue/hood" }, 1);
    expect(hiddenBy(box, [top], 1, {}, names)).toBe(
      "stands from stage m:flue/mouth",
    );
    expect(hiddenBy(box, [top], mouth, {}, names)).toBe(
      "top stands from stage m:flue/hood",
    );
    expect(hiddenBy(box, [top], hood, {}, names)).toBeNull();
    expect(effectiveState(top, mouth, {})).toBe("Hidden");
    expect(effectiveState(top, hood, {})).toBe("Shown");
  });

  it("names the refit stage a base box is gone from", () => {
    const names = ["a", "b", "m:flue/mouth", "m:flue/hood"];
    const box = { stage: 0, until: 2, control: null } as DocBox;
    const on = builtStages(upgrades, { "m:flue": "m:flue/mouth" }, 1);
    expect(hiddenBy(box, [], on, {}, names)).toBe(
      "gone from stage m:flue/mouth",
    );
    expect(hiddenBy(box, [], 1, {}, names)).toBeNull();
  });

  // Fails when goneFrom lists every stage while a refit is edited, or a stage the box does not stand before.
  it("sets a box gone from the stages of the edited refit that follow its own", () => {
    const names = ["a", "b", "m:flue/mouth", "m:flue/hood", "m:pipe/on"];
    const box = (stage: number, kind = "body") => ({ stage, kind }) as DocBox;
    expect(goneFrom(box(0), names, flue)).toEqual([2, 3]);
    expect(goneFrom(box(2), names, flue)).toEqual([3]);
    expect(goneFrom(box(0), names, null)).toEqual([1, 2, 3, 4]);
    expect(goneFrom(box(0, "door"), names, flue)).toEqual([]);
  });

  // Fails when ownBox takes a box of another refit or of the base for the edited refit's.
  it("tells the boxes of the edited refit from the others", () => {
    const own = [0, 2, 3, 4].map((stage) => ownBox({ stage } as DocBox, flue));
    expect(own).toEqual([false, true, true, false]);
    expect(ownBox({ stage: 0 } as DocBox, null)).toBe(true);
  });
});
