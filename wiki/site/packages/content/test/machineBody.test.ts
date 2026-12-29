import { describe, expect, it } from "vitest";
import { machineBody, type MachineParts } from "../src/kinds/machine.js";

const PICTURE = '<span class="pic"><img src="images/x.webp" alt="X"></span>';

function parts(over: Partial<MachineParts>): MachineParts {
  return {
    kind: "station",
    lead: "Lead.",
    picture: PICTURE,
    before: "",
    build: "",
    groups: [],
    run: "",
    wrong: "",
    makes: [],
    elsewhere: "",
    whole: "",
    byproducts: "",
    numbers: [],
    rest: "",
    ...over
  };
}

const MADE = { makes: "1 Nail", from: "Plate", work: "" };

describe("what it makes", () => {
  // Fails if a column no row fills is drawn, or one a row fills is left out.
  it("draws the work column only when a row has work", () => {
    expect(machineBody(parts({ makes: [MADE] }))).toContain("<tr><td>1 Nail</td><td>Plate</td></tr>");
    expect(machineBody(parts({ makes: [MADE] }))).not.toContain("<th>Work</th>");
    const worked = machineBody(parts({ makes: [MADE, { ...MADE, work: "Hammer" }] }));
    expect(worked).toContain("<th>Work</th>");
    expect(worked).toContain("<td>Plate</td><td></td>");
  });
});

describe("a long table of what it makes", () => {
  const rows = (group: string, count: number, from = 0) =>
    Array.from({ length: count }, (_, at) => ({ ...MADE, code: `${group.toLowerCase()}-${from + at}`, group }));
  const long = [...rows("Lathe", 9), ...rows("Cupola", 4), ...rows("Belt", 1), ...rows("Pulley", 1)];

  // Fails if the table stays whole, a group loses its count, or lone rows each keep a group of their own.
  it("folds into named groups with their row counts, lone rows together and last", () => {
    const body = machineBody(parts({ makes: long }));
    const summaries = [...body.matchAll(/<summary>([^<]*)<\/summary>/g)].map((match) => match[1]);

    expect(summaries).toEqual(["Cupola (4)", "Lathe (9)", "Other parts (2)"]);
    expect(body.match(/<details class="makes-group"><summary>/g)).toHaveLength(3);
    expect(body).not.toContain("<details open");
  });

  // Fails if a row has no anchor, or two rows of one code share theirs.
  it("gives every row an anchor of its own", () => {
    const body = machineBody(parts({ makes: [...long, { ...MADE, code: "lathe-0", group: "Lathe" }] }));

    expect(body).toContain('<tr id="make-lathe-0">');
    expect(body).toContain('<tr id="make-lathe-0-2">');
  });

  // Fails if a table under 15 rows folds.
  it("stays whole under fifteen rows", () => {
    expect(machineBody(parts({ makes: rows("Lathe", 14) }))).not.toContain("<details");
    expect(machineBody(parts({ makes: rows("Lathe", 15) }))).toContain("<summary>Lathe (15)</summary>");
  });
});

const CARD = { index: 0, name: "Frame", picture: "", takes: "4 Plate", tool: "" };

describe("machineBody", () => {
  // Fails if the picture of a page with no before block is left bare, where no height cap reaches it.
  it("stands the picture and the lead in an opening block with no jump entry", () => {
    const body = machineBody(parts({ run: "1. Go." }));

    expect(body).toContain(`:::opening\n${PICTURE}\n\nLead.\n:::`);
    expect(body).not.toContain(":::before");
    expect(body.match(/Lead\./g)).toHaveLength(1);
    expect(body).not.toContain('href="#before"');
  });

  // Fails if the before block loses the picture it holds.
  it("keeps the picture in the before block when the page has one", () => {
    const body = machineBody(parts({ before: "Stand a bed first." }));

    expect(body).toContain(`:::before\n${PICTURE}\n\nStand a bed first.\n:::`);
    expect(body).not.toContain(":::opening");
  });

  // Fails if a family with no stage and no recipe keeps its heading.
  it("prints no heading for a group with neither a recipe nor a stage", () => {
    const body = machineBody(
      parts({
        groups: [
          { title: "Empty", pictures: [], recipes: "", ways: "", cards: [], total: "" },
          { title: "Raised", pictures: [], recipes: "", ways: "", cards: [CARD], total: "Needs 4" }
        ]
      })
    );

    expect(body).not.toContain("Empty");
    expect(body).toContain("<h3>Raised</h3>");
  });

  // Fails if the recipe prints under the right-click intro, or without its own heading.
  it("puts the recipes under Craft it, ahead of the right-click intro", () => {
    const body = machineBody(
      parts({
        groups: [{ title: "Raised", pictures: [], recipes: '<table class="recipe"></table>', ways: "", cards: [CARD], total: "" }]
      })
    );

    const craft = body.indexOf("<h3>Craft it</h3>");
    const intro = body.indexOf("right click the part once");
    expect(craft).toBeGreaterThan(-1);
    expect(body.indexOf('<table class="recipe">')).toBeGreaterThan(craft);
    expect(body.indexOf('<table class="recipe">')).toBeLessThan(intro);
    expect(body.indexOf('<ol class="stages">')).toBeGreaterThan(intro);
  });

  // Fails if two groups with recipes run together with no name over each.
  it("names each group when more than one has a recipe", () => {
    const body = machineBody(
      parts({
        groups: [
          { title: "Timber", pictures: [], recipes: "<p>a</p>", ways: "", cards: [], total: "" },
          { title: "Brick", pictures: [], recipes: "<p>b</p>", ways: "", cards: [], total: "" }
        ]
      })
    );

    expect(body).toContain("<h4>Timber</h4>");
    expect(body).toContain("<h4>Brick</h4>");
  });
});
