import { beforeAll, describe, expect, it } from "vitest";
import { mkdtemp, readFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { renderMarkdown } from "../src/markdown.js";
import { defaultPlantOptions, type PlantData, type PlantOptions } from "../src/plant/directive.js";
import type { PlantPage, PlantPicture, PlantRecording, RecordedMachine } from "../src/plant/model.js";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { describeRecorded, formatRecorded, holdSecond, playStop, Plant, stateLine, stillSecond, wrapLines } from "../src/plant/Plant.js";
import { STRINGS } from "../src/strings.js";
import { FIGURE_MEDIA } from "../src/plant/model.js";
import { advance, dotPace, dotsAlong, shaftOffset, trailingFlow, valueAt } from "../src/plant/motion.js";
import { drawioFile, fixtureResolver, recordingsDir } from "./plant-fixture.js";

let frame: string;
let pictured: string;
let data: PlantData;

const BOILER_ISO: PlantPicture = { src: "/renders/abc/boilercornish-iso.png", width: 160, height: 80, block: 192 };

async function frameOf(picture: PlantOptions["picture"]): Promise<{ frame: string; data: PlantData }> {
  const plant = {
    ...defaultPlantOptions([]),
    plants: { drawio: drawioFile, setups: null, recordings: recordingsDir },
    publicDir: path.join(await mkdtemp(path.join(os.tmpdir(), "exwiki-plant-static-")), "plants"),
    resolve: await fixtureResolver(),
    picture
  };
  const { html } = await renderMarkdown(
    '::plant{page="Starter setup" recording="starter"}',
    { section: "current", key: "ppex", validSlugs: new Set(), warnings: [], selfTitle: "Setup" },
    undefined,
    plant
  );
  const dataPath = /data-plant="\/plants\/([^"]+)"/.exec(html)![1]!;
  return {
    frame: /<div class="plant-frame">(.*)<\/div><figcaption>/s.exec(html)![1]!,
    data: JSON.parse(await readFile(path.join(plant.publicDir, dataPath), "utf8")) as PlantData
  };
}

beforeAll(async () => {
  ({ frame, data } = await frameOf(() => Promise.resolve(null)));
  ({ frame: pictured } = await frameOf((code) =>
    Promise.resolve(code === "ppex:boilercornish-north" ? BOILER_ISO : null)
  ));
});

const descOf = (label: string): string =>
  new RegExp(`aria-label="${label}"><desc>([^<]*)</desc>`).exec(frame)?.[1] ?? "";

describe("the static frame", () => {
  // Fails if a linked box renders as a plain group, or an unlinked one gains a link.
  it("holds one link per linked box, at its resolved route", () => {
    const hrefs = [...frame.matchAll(/<a class="plant-box" href="([^"]+)"/g)].map(
      (match) => match[1]
    );
    expect(hrefs.sort()).toEqual(
      Object.values(data.links)
        .map((link) => link.route)
        .sort()
    );
    expect(hrefs).toEqual(
      expect.arrayContaining(["/current/ppex/boilercornish/", "/current/ppex/enginewatt/"])
    );
    expect(frame).toMatch(/<g class="plant-box" tabindex="0" role="group" aria-label="Chimney">/);
    expect(frame).toMatch(/<a class="plant-box" href="\/current\/ppex\/boilercornish\/" aria-label="Boiler, Cornish Boiler page">/);
  });

  // Fails if the frame opens at second 0 (heating, no flow) or drops the steady mean beside each value.
  it("describes each box and run at its steady state", () => {
    expect(descOf("steam")).toBe(
      "steam; medium: Steam; flow: 32 l/s, steady 32 l/s; pressure: 2.1 atm, steady 2.1 atm; " +
        "temperature: 150 C, steady 150 C; volume: 40 L, steady 40 L"
    );
    expect(descOf("Boiler, Cornish Boiler page")).toContain("state: boiling; water: 480 L, steady 480 L");
  });

  // Fails if a card's state line is not read at the frame's second or not coloured by its state word.
  it("writes each card's state line at the last second, coloured by its state", () => {
    expect(frame).toMatch(
      /<text class="plant-state" text-anchor="(start|middle|end)" font-size="11" style="fill:var\(--accent-2\)[^"]*"><tspan[^>]*>boiling, 2\.1 atm<\/tspan>/
    );
    expect(frame).toMatch(/style="fill:var\(--accent-2\)[^"]*"><tspan[^>]*>drawing<\/tspan>/);
  });

  // Fails if a pictured box draws no render, draws it off its aspect or outside its box, or a box with none gains one.
  it("draws a pictured box's render inside its box at its own aspect", () => {
    const boiler = /<a class="plant-box" href="\/current\/ppex\/boilercornish\/"[^>]*>(.*?)<\/a>/s.exec(pictured)![1]!;
    const image = /<image href="\/renders\/abc\/boilercornish-iso\.png" x="([\d.]+)" y="([\d.]+)" width="([\d.]+)" height="([\d.]+)"/.exec(boiler);
    expect(image).not.toBeNull();
    const [x, y, width, height] = image!.slice(1).map(Number) as [number, number, number, number];
    expect(width / height).toBeCloseTo(2);
    expect(x).toBeGreaterThanOrEqual(100);
    expect(y).toBeGreaterThanOrEqual(100);
    expect(x + width).toBeLessThanOrEqual(180);
    expect(y + height).toBeLessThanOrEqual(160);
    expect(width).toBeGreaterThanOrEqual(40);
    const chimney = /<g class="plant-box" tabindex="0" role="group" aria-label="Chimney">(.*?)<\/g>/s.exec(pictured)![1]!;
    expect(chimney).not.toContain("<image");
    expect(frame).not.toContain("<image");
  });

  // Fails if the controls are live in the frame or the slider stands anywhere but the last second.
  it("holds the controls disabled, the slider at the last second", () => {
    expect(frame).toContain('<button type="button" disabled>');
    expect(frame).toMatch(
      /<input type="range" min="0" max="60" step="1" disabled[^>]*aria-valuetext="1 min 0 s" value="60">/
    );
  });

  // Fails if the legend names media the figure's pipes do not carry, or leaves out one they do,
  // or drops the spacing, arrow or state entry.
  it("draws a legend of the figure's media, its dots, its arrows and its state line", () => {
    const legend = /<g class="plant-legend"[^>]*>(.*?)<\/g><g class="plant-run"/s.exec(frame)![1]!;
    const entries = [...legend.matchAll(/<g data-sample="([a-z]+)">.*?<tspan[^>]*>([^<]+)<\/tspan><\/text><\/g>/gs)].map(
      (match) => `${match[1]}: ${match[2]}`
    );
    expect(entries).toEqual([
      "medium: Steam",
      "medium: Water",
      "spacing: dot spacing: closer is more flow",
      "arrow: flow direction",
      "state: second card line: machine state"
    ]);
  });

  // Fails if two dots of the spacing sample come closer than a dot's radius, or one runs past its line.
  it("draws the spacing sample's dots apart and on its line", () => {
    const sample = /<g data-sample="spacing"><g><line x1="([\d.]+)"[^>]*x2="([\d.]+)"[^>]*>(.*?)<\/g>/s.exec(frame)!;
    const [start, end] = [Number(sample[1]), Number(sample[2])];
    const dots = [...sample[3]!.matchAll(/<circle cx="([\d.]+)"[^>]*r="([\d.]+)"/g)].map((match) => ({ x: Number(match[1]), r: Number(match[2]) }));
    expect(dots).toHaveLength(4);
    for (const [index, dot] of dots.entries()) {
      expect(dot.x - dot.r).toBeGreaterThanOrEqual(start);
      expect(dot.x + dot.r).toBeLessThanOrEqual(end);
      if (index > 0) expect(dot.x - dots[index - 1]!.x - 2 * dot.r).toBeGreaterThanOrEqual(dot.r);
    }
  });

  // Fails if the dots take any phase but 0: the first dot of the steam main sits on its first point.
  it("draws the dots at a fixed phase", () => {
    expect(frame).toContain('<circle class="plant-dot" cx="180" cy="130"');
  });
});

describe("plant motion", () => {
  // Fails if a value is read from a change after the second, or before the series starts.
  it("reads a series at a second from the last change at or before it", () => {
    const series: [number, number][] = [
      [0, 0],
      [3, 32]
    ];
    expect(valueAt(series, 2.9)).toBe(0);
    expect(valueAt(series, 3)).toBe(32);
    expect(valueAt([[5, 1]], 4)).toBeUndefined();
  });

  // Fails if the mean covers anything but the five whole seconds ending at the second.
  it("means the flow over the five seconds ending at the second", () => {
    const series: [number, number][] = [
      [0, 0],
      [10, 10]
    ];
    expect(trailingFlow(series, 12.5)).toBe(6);
    expect(trailingFlow(series, 1)).toBe(0);
  });

  // Fails if speed or spacing loses its clamp, or a still pipe gets a pace.
  it("paces dots by flow inside their clamps", () => {
    expect(dotPace(0)).toBeNull();
    expect(dotPace(10)).toEqual({ speed: 40, spacing: 24 });
    expect(dotPace(1)).toEqual({ speed: 12, spacing: 48 });
    expect(dotPace(100)).toEqual({ speed: 120, spacing: 14 });
  });

  // Fails if the dots restart at each corner instead of keeping their spacing round it.
  it("spaces dots along the whole polyline", () => {
    const dots = dotsAlong(
      [
        { x: 0, y: 0 },
        { x: 10, y: 0 },
        { x: 10, y: 10 }
      ],
      6,
      1
    );
    expect(dots).toEqual([
      { x: 1, y: 0 },
      { x: 7, y: 0 },
      { x: 10, y: 3 },
      { x: 10, y: 9 }
    ]);
  });

  // Fails if playback runs past the last second, keeps playing there, or reduced motion moves the dots.
  it("plays at thirty recorded seconds a second and stops at the last", () => {
    expect(advance({ second: 0, playing: true, clock: 0 }, 0.5, false, 60)).toEqual({
      second: 15,
      playing: true,
      clock: 0.5
    });
    expect(advance({ second: 50, playing: true, clock: 0 }, 1, false, 60)).toEqual({
      second: 60,
      playing: false,
      clock: 1
    });
    expect(advance({ second: 50, playing: true, clock: 2 }, 0.1, true, 60)).toEqual({
      second: 53,
      playing: true,
      clock: 2
    });
  });

  // Fails if a line is wrapped by a flat advance instead of the glyphs' own: "iiii iiii" is
  // 26.8 px and fits 40, "WWWW WWWW" is 88.4 px and does not.
  it("wraps a label by the advances of its glyphs", () => {
    expect(wrapLines(["iiii iiii"], 40, 12)).toEqual(["iiii iiii"]);
    expect(wrapLines(["WWWW WWWW"], 40, 12)).toEqual(["WWWW", "WWWW"]);
    expect(wrapLines(["Cornish boiler north"], 80, 12)).toEqual(["Cornish boiler", "north"]);
  });

  // Fails if the cell's padding is taken off the wrapping width: "2l/s water in" is 67 px
  // in a 70 px cell, which draw.io draws on one line.
  it("fits a line whose width is within the cell's", () => {
    expect(wrapLines(["2l/s water in"], 70, 12)).toEqual(["2l/s water in"]);
  });

  // Fails if a line wraps on any overrun: "32l/s steam out" is 85.04 px in an 85 px cell, which
  // draw.io draws on one line.
  it("keeps a line that overruns its cell by less than a pixel", () => {
    expect(wrapLines(["32l/s steam out"], 85, 12)).toEqual(["32l/s steam out"]);
  });

  // Fails if a bold label is measured at the regular weight: "Cornish boiler" is 74.8 px
  // regular and 77.6 px semibold in a 76 px cell.
  it("measures a bold label at the semibold weight", () => {
    expect(wrapLines(["Cornish boiler"], 76, 12, false)).toEqual(["Cornish boiler"]);
    expect(wrapLines(["Cornish boiler"], 76, 12, true)).toEqual(["Cornish", "boiler"]);
  });

  // Fails if a character outside printable ASCII is given no width.
  it("gives a character outside ASCII the fallback advance", () => {
    expect(wrapLines(["\u00e9\u00e9\u00e9\u00e9 \u00e9\u00e9\u00e9\u00e9"], 40, 12)).toEqual([
      "\u00e9\u00e9\u00e9\u00e9",
      "\u00e9\u00e9\u00e9\u00e9"
    ]);
  });
});

const SHAFT: RecordedMachine = {
  code: "game:shaft",
  series: { state: [[0, "turning"]], speed: [[0, 2.5]], pressure: [[0, 3.14], [60, 1]] },
  units: { speed: "rad/s", pressure: "atm" },
  steady: {},
  constants: {}
};

function figureData(change: (page: PlantPage, recording: PlantRecording) => void = () => {}): PlantData {
  const page: PlantPage = {
    name: "Shaft",
    boxes: [{ id: "b", x: 0, y: 0, width: 160, height: 80, lines: ["Wheel"], fontSize: 12, bold: false, italic: false, align: "center", verticalAlign: "middle", machine: "m" }],
    runs: [
      { kind: "machine", id: "m", medium: "air", series: "speed", edges: [{ id: "m#0", points: [{ x: 200, y: 40 }, { x: 600, y: 40 }], medium: "air", startArrow: false, endArrow: true, dashed: false }] }
    ],
    decorative: [],
    texts: [],
    warnings: [],
    counts: { vertices: 1, edges: 1 },
    layers: []
  };
  const recording: PlantRecording = {
    schema: 1,
    setup: "s",
    game: "1.22.7",
    mods: {},
    seconds: 100,
    steady: [20, 40],
    runs: {},
    machines: { m: structuredClone(SHAFT) }
  };
  change(page, recording);
  return { pipeline: 4, page, links: {}, pictures: {}, recording };
}

const markup = (data: PlantData): string => renderToStaticMarkup(createElement(Plant, { data, placeholder: true }));
const dotsOf = (html: string): number => (html.match(/class="plant-dot"/g) ?? []).length;

describe("a figure's series, pace and rest", () => {
  // Fails if a run's dots follow "vent" instead of its own series.
  it("draws a machine run's dots from its own series", () => {
    expect(dotsOf(markup(figureData()))).toBeGreaterThan(0);
    expect(dotsOf(markup(figureData((_, r) => { r.machines.m!.series.speed = [[0, 0]]; })))).toBe(0);
  });

  // Fails if the page's pace for the series' unit is not applied to the flow.
  it("scales the dots by the page's pace for the series' unit", () => {
    const plain = dotsOf(markup(figureData()));
    const paced = dotsOf(markup(figureData((p) => { p.pace = { "rad/s": 20 }; })));
    expect(paced).toBeGreaterThan(plain);
    expect(dotsOf(markup(figureData((p) => { p.pace = { "l/s": 20 }; })))).toBe(plain);
  });

  // Fails if the rest second is the last second, not the steady window's end, or the frame is ignored.
  it("rests at the steady end, or at the frame when one is set", () => {
    const data = figureData();
    expect(holdSecond(data.recording)).toBe(40);
    expect(stillSecond(data.page, data.recording)).toBe(40);
    expect(stillSecond({ frame: 7 }, data.recording)).toBe(7);
    expect(markup(data)).toContain('aria-valuetext="40 s" value="40"');
    expect(markup(figureData((p) => { p.frame = 7; }))).toContain('value="7"');
    expect(holdSecond({ seconds: 30, steady: [20, 40] })).toBe(30);
    expect(markup(data)).toContain('max="100"');
  });

  // Fails if autoplay runs past the hold, or stops at the hold again once past it.
  it("stops autoplay at the hold and runs on to the last second from it", () => {
    expect(playStop(0, 40, 100)).toBe(40);
    expect(playStop(39, 40, 100)).toBe(40);
    expect(playStop(40, 40, 100)).toBe(100);
    expect(advance({ second: 39, playing: true, clock: 0 }, 1, false, playStop(39, 40, 100)).second).toBe(40);
    expect(advance({ second: 39, playing: true, clock: 0 }, 1, false, playStop(39, 40, 100)).playing).toBe(false);
    expect(advance({ second: 40, playing: true, clock: 0 }, 1, false, playStop(40, 40, 100)).second).toBe(70);
  });

  // Fails if a card's line ignores the cell's series list, prints a number with another unit or decimals, or reads past the frame.
  it("prints a card's line from its listed series", () => {
    expect(stateLine(SHAFT, 10, ["state", "speed"])).toBe("turning, 2.5 rad/s");
    expect(stateLine(SHAFT, 10, ["speed", "state"])).toBe("2.5 rad/s, turning");
    expect(stateLine(SHAFT, 10)).toBe("turning, 2.1 atm");
    expect(markup(figureData((p) => { p.boxes[0]!.line = ["speed"]; }))).toContain(">2.5 rad/s<");
  });

  // Fails if the record's placeholder state "x" is printed on a card or in a description.
  it("does not print a state that is only x", () => {
    const placeholder: RecordedMachine = { ...SHAFT, series: { ...SHAFT.series, state: [[0, "x"]] } };
    expect(stateLine(placeholder, 10)).toBe("2.1 atm");
    expect(stateLine(placeholder, 10, ["state", "speed"])).toBe("2.5 rad/s");
    expect(describeRecorded(placeholder, 10, [20, 40]).some((row) => row.startsWith("state"))).toBe(false);
  });

  // Fails if a new state word does not take the active colour.
  it("colours turning as active", () => {
    expect(markup(figureData())).toMatch(/style="fill:var\(--accent-2\)[^"]*"><tspan[^>]*>turning,/);
  });
});

describe("the shaft line", () => {
  // Fails if a stopped shaft's dashes move (offset not 0 at pace null) or a turning one's stand.
  it("advances its dashes only while the series is above 0", () => {
    expect(shaftOffset(null, 12)).toBe(0);
    const pace = dotPace(2 * 0.876)!;
    expect(shaftOffset(pace, 3)).toBe(-3 * pace.speed);
    expect(shaftOffset(pace, 3)).not.toBe(0);
  });

  // Fails if the legend prints the capitalised word instead of the mapped name.
  it("names the legend entries from the strings map", () => {
    expect(STRINGS.plant.legend.media["mechanical"]).toBe("Shaft");
    expect(STRINGS.plant.legend.media["molten-pigiron"]).toBe("Molten pig iron");
  });
});

describe("the scheme tokens", () => {
  // Fails if a FIGURE_MEDIA word lacks its --medium token in any of the three scheme blocks.
  it("defines every figure medium in all three blocks", async () => {
    const css = await readFile(path.join(import.meta.dirname, "../../../apps/site/src/styles/base.css"), "utf8");
    for (const medium of FIGURE_MEDIA) {
      const count = css.split(`--medium-${medium}:`).length - 1;
      expect(count, medium).toBe(3);
    }
  });
});

describe("a figure with a port on its render", () => {
  // Fails if the boxes are drawn after the pipes, so a pipe carried onto a render is hidden by it.
  it("draws the boxes under the pipes", () => {
    expect(frame.indexOf('class="plant-box"')).toBeLessThan(frame.indexOf('class="plant-pipe"'));
  });
  // Fails if the pipes' hover layer is drawn after the ports, so a port's marker cannot be hovered.
  it("draws a port above the pipes' hover layer", () => {
    const moved = structuredClone(data);
    const edge = moved.page.runs[0]!.edges[0]!;
    const end = edge.points[edge.points.length - 1]!;
    moved.page.boxes[0]!.ports = [{ id: "p", side: "w", x: end.x, y: end.y, label: "P" }];
    const html = renderToStaticMarkup(createElement(Plant, { data: moved, placeholder: true }));
    expect(html.lastIndexOf('class="plant-run"')).toBeLessThan(html.indexOf('aria-label="P"'));
  });
  // Fails if the marker stays on the box's edge or the pipe stops there.
  it("carries the pipe and the marker to the inset point", () => {
    const moved = structuredClone(data);
    const box = moved.page.boxes[0]!;
    const edge = moved.page.runs[0]!.edges[0]!;
    const end = edge.points[edge.points.length - 1]!;
    box.ports = [{ id: "p", side: "w", x: end.x, y: end.y, label: "P", inset: 0.25 }];
    moved.pictures[box.id] = BOILER_ISO;
    const html = renderToStaticMarkup(createElement(Plant, { data: moved, placeholder: true }));
    const image = /<image[^>]* x="([-\d.]+)"[^>]* width="([\d.]+)"/.exec(html)!;
    const x = Number(image[1]) + Number(image[2]) * 0.25;
    expect(html).toContain(`<circle cx="${x}" cy="${end.y}" r="4"`);
    expect(html).toContain(` ${x},${end.y}"`);
  });
});

describe("a pressure in atm", () => {
  // Fails if a pressure prints as recorded, absolute, or in kPa at 1 atm and over.
  it("is shown over the outside air", () => {
    expect(formatRecorded(3.511, "atm")).toBe("2.511 atm");
    expect(formatRecorded(2, "atm")).toBe("1 atm");
  });

  // Fails if a pressure under 1 atm stays in atm or drops its decimal.
  it("is in kPa at one decimal under 1 atm", () => {
    expect(formatRecorded(1.5, "atm")).toBe("50.7 kPa");
    expect(formatRecorded(1.987, "atm")).toBe("100.0 kPa");
  });

  // Fails if the outside air prints in kPa, or a run under it prints a negative figure.
  it("is 0 atm at the outside air and under it", () => {
    expect(formatRecorded(1, "atm")).toBe("0 atm");
    expect(formatRecorded(0.983, "atm")).toBe("0 atm");
    expect(formatRecorded(0, "atm")).toBe("0 atm");
  });
});

describe("a recording in a player's units", () => {
  // Fails if an axle speed stays the game's own, a pressure stays in atm, or a value keeps its decimals.
  it("shows turns a minute, kPa over the outside air, L/s and whole units", () => {
    expect(formatRecorded(0.219, "rad/s", true)).toBe("10 turns a minute");
    expect(formatRecorded(1.051, "atm", true)).toBe("5 kPa");
    expect(formatRecorded(416.86, "l/s", true)).toBe("417 L/s");
    expect(formatRecorded(933.356, "u", true)).toBe("933 units");
    expect(formatRecorded(1575.9, "C", true)).toBe("1576 C");
    expect(formatRecorded(1, "flag", true)).toBe("yes");
    expect(formatRecorded(0, "flag", true)).toBe("no");
  });

  // Fails if a small value that is not zero reads as zero.
  it("keeps a decimal where a whole number would read 0", () => {
    expect(formatRecorded(0.3, "u/s", true)).toBe("0.3 units a second");
    expect(formatRecorded(0, "u/s", true)).toBe("0 units a second");
  });

  // Fails if the steady mean or a machine's constant stays in the recorded unit, or a load is called units.
  it("turns the tooltip's rows, leaving a blower's load a bare share", () => {
    const blower = {
      code: "a:b",
      units: { speed: "rad/s", load: "u" },
      series: { speed: [[0, 0.219]], load: [[0, 0.561]] },
      steady: { speed: 0.219 },
      constants: { rated: [1.051, "atm"] }
    } as unknown as Parameters<typeof describeRecorded>[0];

    expect(describeRecorded(blower, 1, [0, 2], true)).toEqual([
      "speed: 10 turns a minute, steady 10 turns a minute",
      "load: 0.56",
      "rated: 5 kPa"
    ]);
  });
});
