#!/usr/bin/env node
// Stands in for `exlib-shapes schematic`, `block` and `item`: writes the
// same file names and manifest shape the real tool does, from a fixture's
// `--out` directory, and appends its own argument line to STUB_LOG per
// invocation so a test can check the cache avoided a second run and inspect
// what was passed (the subcommand, --angle, --variant, and so on).
//
// STUB_BASE (default 0) is the lowest layer's Y, and STUB_PLAN_NUMBERS, a JSON
// array of number arrays, draws those numbered cells, one array per layer.
// STUB_LAYERS (default 3) controls how many plan layers a schematic writes,
// so a test can pin that every layer's image reaches the figure, not just the
// first. STUB_WARNINGS, a JSON array, is copied into the manifest's
// `warnings` field. STUB_FAIL, if set, makes the process exit non-zero before
// writing anything, standing in for a broken tool. STUB_NO_BLOCK makes the
// `block` subcommand fail the way a tool that does not know it does.
// STUB_REJECT_VARIANT names one variant the block command refuses, standing
// for a tool whose expansion of a family differs from the catalogue's. A
// block render writes a footprint plan when the blocktype declares filler
// cells, as the tool does. STUB_SAME_PLANS draws every layer alike but for
// the caption the tool writes inside each plan, which is what a repeated
// course looks like. STUB_FRONT overrides the manifest's `front`, which
// otherwise is the side opposite the drawn variant's facing, as the tool
// computes it. STUB_THIN is a comma list of views drawn a few pixels tall,
// standing for a flat model seen edge-on. STUB_NO_ITEM makes the `item`
// subcommand fail the way a tool that does not know it does. A `render` with
// `--anim` writes one real 4x3 PNG per frame, its colour drawn from the frame,
// named `<stem>-<view>-f<frame>.png` as the tool names them; STUB_DROP_FRAME
// leaves the last frame out, standing for a tool that wrote fewer than asked.
// STUB_INPUT_LOG names a file the text of a `render` input is appended to.
import { spawnSync } from "node:child_process";
import { appendFileSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import path from "node:path";
import { createInterface } from "node:readline";
import { crc32, deflateSync } from "node:zlib";
import JSON5 from "json5";

const args = process.argv.slice(2);

// `batch` answers one JSON array of arguments per input line by running this stub on it.
if (args[0] === "batch") {
  for await (const line of createInterface({ input: process.stdin })) {
    const done = spawnSync(process.execPath, [process.argv[1], ...JSON.parse(line)], { encoding: "utf8" });
    process.stdout.write(`${JSON.stringify({ code: done.status ?? 1, stdout: done.stdout, stderr: done.stderr })}\n`);
  }
  process.exit(0);
}

if (process.env["STUB_LOG"] !== undefined) appendFileSync(process.env["STUB_LOG"], `${args.join(" ")}\n`);

if (args[0] === "fingerprint") {
  process.stdout.write("stub\n");
  process.exit(0);
}

if (process.env["STUB_FAIL"] !== undefined) {
  process.stderr.write("stub-exlib-shapes: forced failure\n");
  process.exit(1);
}

const command = args[0];
if (command === "render" && process.env["STUB_INPUT_LOG"] !== undefined) {
  appendFileSync(process.env["STUB_INPUT_LOG"], `${readFileSync(args[1], "utf8")}\n`);
}
function stubMissing() {
  const names = process.env["STUB_MISSING_TEXTURES"] ?? "";
  return names === "" ? [] : names.split(", ");
}

if (command !== "schematic" && command !== "block" && command !== "item" && command !== "render") {
  process.stderr.write(`stub-exlib-shapes: no such command: ${command}\n`);
  process.exit(2);
}

if (command === "block" && process.env["STUB_NO_BLOCK"] !== undefined) {
  process.stderr.write("exlib-shapes: no such command: block\n");
  process.exit(2);
}

if (command === "item" && process.env["STUB_NO_ITEM"] !== undefined) {
  process.stderr.write("exlib-shapes: no such command: item\n");
  process.exit(2);
}

const file = args[1];
const outIndex = args.indexOf("--out");
const viewsIndex = args.indexOf("--views");
if (file === undefined || outIndex === -1 || (command !== "item" && viewsIndex === -1)) {
  process.stderr.write("stub-exlib-shapes: missing --out or --views\n");
  process.exit(1);
}

const out = args[outIndex + 1];
const stem = path.basename(file, ".json");
const thin = (process.env["STUB_THIN"] ?? "").split(",").filter(Boolean);
const warnings = process.env["STUB_WARNINGS"] !== undefined ? JSON.parse(process.env["STUB_WARNINGS"]) : [];

mkdirSync(out, { recursive: true });

function write(name, content) {
  const full = path.join(out, name);
  writeFileSync(full, content);
  return full;
}

// A PNG whose header declares the size the caller wants: the 8-byte
// signature, then the IHDR chunk with its width and height. Only the header
// is real, which is all the generator reads a drawing's size from.
function writePng(name, width, height) {
  const header = Buffer.alloc(24);
  header.writeUInt32BE(0x89504e47, 0);
  header.writeUInt32BE(0x0d0a1a0a, 4);
  header.writeUInt32BE(13, 8);
  header.write("IHDR", 12, "ascii");
  header.writeUInt32BE(width, 16);
  header.writeUInt32BE(height, 20);
  return write(name, Buffer.concat([header, Buffer.from(name)]));
}

// A valid RGBA PNG of one colour, the shade given in 0..255.
function solidPng(width, height, shade) {
  const chunk = (type, data) => {
    const length = Buffer.alloc(4);
    length.writeUInt32BE(data.length);
    const body = Buffer.concat([Buffer.from(type, "ascii"), data]);
    const crc = Buffer.alloc(4);
    crc.writeUInt32BE(crc32(body));
    return Buffer.concat([length, body, crc]);
  };
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(width, 0);
  ihdr.writeUInt32BE(height, 4);
  ihdr[8] = 8;
  ihdr[9] = 6;
  const row = Buffer.concat([Buffer.from([0]), Buffer.alloc(width * 4, 0)]);
  for (let x = 0; x < width; x++) row.set([shade, 255 - shade, 128, 255], 1 + x * 4);
  const raw = Buffer.concat(Array.from({ length: height }, () => row));
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk("IHDR", ihdr),
    chunk("IDAT", deflateSync(raw)),
    chunk("IEND", Buffer.alloc(0))
  ]);
}

// The game's four horizontal facings, the states a group that loads them from
// `abstract/horizontalorientation` stands for.
const FACINGS = ["north", "east", "south", "west"];

// The codes a blocktype file expands to, the way the game does: a group's own
// `states`, and the facings for a group that loads the game's horizontal
// orientations, whether or not it names a `code` of its own. Null when a group
// loads states this stub cannot know, and then any variant is accepted. The
// file's own `allowedVariants` and `skipVariants` are left out: they only ever
// remove codes, so ignoring them never rejects a code the tool would draw.
function expandVariants(source) {
  let raw;
  try {
    raw = JSON5.parse(source);
  } catch {
    return null;
  }
  let codes = [typeof raw.code === "string" ? raw.code : ""];
  for (const group of Array.isArray(raw.variantgroups) ? raw.variantgroups : []) {
    let states = Array.isArray(group.states) ? group.states : [];
    if (states.length === 0) {
      if (typeof group.loadFromProperties !== "string") continue;
      if (!/horizontalorientation/i.test(group.loadFromProperties)) return null;
      states = FACINGS;
    }
    if (Array.isArray(group.allowedVariants)) states = states.filter((state) => group.allowedVariants.includes(state));
    if (Array.isArray(group.skipVariants)) states = states.filter((state) => !group.skipVariants.includes(state));
    codes = codes.flatMap((code) => states.map((state) => `${code}-${state}`));
  }
  return codes;
}

// The side a machine's front faces: the opposite of the facing its drawn
// variant carries, and nothing for a family that faces no way.
const OPPOSITE = { north: "south", east: "west", south: "north", west: "east" };

function frontOf(variant) {
  if (process.env["STUB_FRONT"] !== undefined) return process.env["STUB_FRONT"];
  const facing = String(variant).split("-").find((segment) => OPPOSITE[segment] !== undefined);
  return facing === undefined ? null : OPPOSITE[facing];
}

// The variant a caller that names none is drawn: the first code with a north
// segment, the way the tool takes the north-facing member of a family.
function northFacing(codes) {
  return (codes ?? []).find((code) => code.split("-").includes("north")) ?? null;
}

// The legend the tool writes: one row per `blockNumbers` selector of the
// blocktype's own layout, numbered as the mod numbers them and renumbered
// sequentially for the drawing. A file with no layout falls back to a fixed
// legend, which is what the schematic fixtures are read against.
// STUB_NO_DISPLAY drops the `display` field from every row, which is what a
// tool that prints no number inside a plan cell writes.
const FALLBACK_LEGEND = [
  { number: 1, display: 1, selector: "game:cobble", representative: "game:cobble", color: "#111111", optional: false },
  { number: 2, display: 2, selector: "game:log-*", representative: null, color: "#222222", optional: true },
  {
    number: 8,
    display: 3,
    selector: "game:cokebrick-*",
    representative: "game:cokebrick-hard",
    color: "#333333",
    optional: false
  }
];

// The tool resolves each wildcard selector to one code it actually drew; the
// fixture's one wildcard that no lang entry names is answered here, so a page
// has a representative to fall back on.
const REPRESENTATIVES = { "game:cokebrick-*": "game:cokebrick-hard" };

const numbersDrawn = process.env["STUB_NO_DISPLAY"] === undefined;

function displayed(row) {
  if (numbersDrawn) return row;
  const { display, ...rest } = row;
  return rest;
}

function legendOf(file) {
  let numbers;
  try {
    numbers = JSON5.parse(readFileSync(file, "utf8")).attributes?.multiblockStructure?.blockNumbers;
  } catch {
    numbers = undefined;
  }
  if (numbers === undefined) return FALLBACK_LEGEND.map(displayed);
  return Object.entries(numbers).map(([selector, number], at) => displayed({
    number,
    display: at + 1,
    selector,
    representative: REPRESENTATIVES[selector] ?? (/[*@]/.test(selector) ? null : selector),
    color: `#${String(at + 1).padStart(2, "0")}11${String(at + 1).padStart(2, "0")}`,
    optional: /air/.test(selector)
  }));
}

if (command === "schematic") {
  const layers = process.env["STUB_LAYERS"] !== undefined ? Number(process.env["STUB_LAYERS"]) : 3;
  const same = process.env["STUB_SAME_PLANS"] !== undefined;
  const files = [];
  const plans = [];
  const base = Number(process.env["STUB_BASE"] ?? 0);
  const drawn = process.env["STUB_PLAN_NUMBERS"] === undefined ? null : JSON.parse(process.env["STUB_PLAN_NUMBERS"]);
  for (let y = base; y < base + (drawn?.length ?? layers); y++) {
    // The real tool captions every plan with its own layer inside the SVG and
    // draws that layer's cells; two courses drawn alike differ in the caption
    // alone.
    const cells =
      drawn !== null
        ? drawn[y - base]
            .map((n, x) => `<rect class="cell" x="${x}" fill="#eeeeee"/><text class="number">${n}</text>`)
            .join("")
        : same
          ? '<rect class="cell"/>'
          : `<rect class="cell" y="${y}"/><text class="number">1</text>`;
    const plan = write(`${stem}-plan-y${y}.svg`, `<svg width="272" height="302"><text>Layer ${y}</text><text class="edge" x="192">north</text>${cells}</svg>`);
    files.push(plan);
    plans.push({ file: plan, layer: y });
  }
  files.push(writePng(`${stem}-iso.png`, 640, 480));

  let isPlanned = false;
  try {
    isPlanned = JSON5.parse(readFileSync(file, "utf8")).planned !== undefined;
  } catch {
    isPlanned = false;
  }
  // A planned layout's manifest carries an empty legend and the glyphs its
  // plans are written in.
  const planned = isPlanned
    ? {
        copy: "copy.json",
        frameTurn: 0,
        layers: plans.map((plan) => ({ layer: plan.layer, rows: ["_ m"] })),
        glyphs: [
          { glyph: "_", meaning: "cell with boxes" },
          { glyph: "m", meaning: "marked cell" }
        ]
      }
    : undefined;

  writeFileSync(
    path.join(out, `${stem}.json`),
    JSON.stringify({
      files,
      plans,
      front: process.env["STUB_FRONT"] ?? null,
      legend: isPlanned ? [] : legendOf(file),
      ...(planned === undefined ? {} : { planned }),
      warnings
    })
  );
} else if (command === "render") {
  // Prints what the real command does: the written paths, then the missing textures line.
  const views = (args[viewsIndex + 1] ?? "iso").split(",");
  const animIndex = args.indexOf("--anim");
  let written;
  if (animIndex === -1) {
    written = views.map((view) => write(`${stem}-${view}.png`, readFileSync(file, "utf8")));
  } else {
    const framesIndex = args.indexOf("--frames");
    let frames = (framesIndex === -1 ? "0" : args[framesIndex + 1]).split(",");
    if (process.env["STUB_DROP_FRAME"] !== undefined) frames = frames.slice(0, -1);
    written = views.flatMap((view) =>
      frames.map((frame) => write(`${stem}-${view}-f${frame}.png`, solidPng(4, 3, Math.round(Number(frame) * 7) % 256)))
    );
  }
  const missingTextures = process.env["STUB_MISSING_TEXTURES"] ?? "";
  process.stdout.write(`${written.join("\n")}\nmissing textures: [${missingTextures}]\n`);
} else if (command === "item") {
  const source = readFileSync(file, "utf8");
  const codes = expandVariants(source);
  const variantIndex = args.indexOf("--variant");
  const variant = variantIndex === -1 ? (codes?.[0] ?? stem) : args[variantIndex + 1];
  const files = [writePng(`${stem}-icon.png`, 64, 64)];
  if (source.includes("shape")) files.push(writePng(`${stem}-iso.png`, 128, 128));

  writeFileSync(
    path.join(out, `${stem}.json`),
    JSON.stringify({ files, variant, front: null, missingTextures: stubMissing(), warnings })
  );
} else {
  const source = readFileSync(file, "utf8");
  const codes = expandVariants(source);
  const variantIndex = args.indexOf("--variant");
  const wanted = variantIndex === -1 ? null : args[variantIndex + 1];

  if (wanted !== null && (process.env["STUB_REJECT_VARIANT"] === wanted || (codes !== null && !codes.includes(wanted)))) {
    const listed = codes === null || codes.length === 0 ? "the file expanded to none" : codes.join(", ");
    process.stderr.write(`no such variant: ${wanted} (${listed})\n`);
    process.exit(1);
  }

  const variant = wanted ?? northFacing(codes) ?? codes?.[0] ?? `${stem}-north`;
  const views = (args[viewsIndex + 1] ?? "").split(",").filter(Boolean);
  const files = views.map((view) =>
    writePng(`${stem}-${view}.png`, 192, thin.includes(view) ? 4 : 192)
  );
  if (source.includes("fillerOffsets")) files.push(write(`${stem}-footprint.svg`, "<svg/>"));

  writeFileSync(
    path.join(out, `${stem}.json`),
    JSON.stringify({ files, variant, front: frontOf(variant), missingTextures: stubMissing(), warnings })
  );
}
