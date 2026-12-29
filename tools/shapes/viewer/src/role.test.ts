import { describe, expect, it } from "vitest";
import type { ControlInfo, DocBox } from "./api";
import {
  drawKind,
  kindText,
  lockedBy,
  reaches,
  roleOf,
  withControl,
  type Role,
} from "./role";

const ctl = (id: string, kind: string): ControlInfo => ({
  id,
  kind,
  stage: 0,
  words: null,
  tracked: false,
  within: null,
  form: null,
});
const controls = [ctl("tunneldoor", "door"), ctl("irontap", "tap")];
const box = (
  kind: string,
  control: string | null,
  leaf?: string,
  sw: [boolean, boolean, boolean] = [true, true, true],
) =>
  ({
    uid: "0,0,0/0",
    kind,
    control,
    leaf: leaf ?? null,
    stage: 0,
    until: null,
    box: [0, 0, 0, 1, 1, 1],
    collides: sw[0],
    selects: sw[1],
    particles: sw[2],
  }) as DocBox;

const block: Role = {
  control: null,
  collides: true,
  selects: false,
  particles: false,
  shown: null,
};

// Fails when a box's switches are read from its kind instead of the three the server sends.
describe("role mapping", () => {
  it("reads the switches, the control and a door's leaf from the box", () => {
    expect(
      roleOf(box("door", "tunneldoor", "open", [false, true, false])),
    ).toEqual({
      control: "tunneldoor",
      collides: false,
      selects: true,
      particles: false,
      shown: "open",
    });
    expect(
      roleOf(box("collision", null, undefined, [true, false, true])),
    ).toEqual({
      control: null,
      collides: true,
      selects: false,
      particles: true,
      shown: null,
    });
  });

  it("starts a door control shut and a plain control selecting", () => {
    expect(withControl(controls, block, "tunneldoor").shown).toBe("shut");
    const plain = withControl(controls, block, "irontap");
    expect(plain.selects).toBe(true);
    expect(plain.shown).toBeNull();
    expect(withControl(controls, plain, null).shown).toBeNull();
  });
});

// Fails when a control's selection or a block's last switch can be switched off.
describe("lockedBy", () => {
  it("locks Selects for a control, C and S for a door, and the last switch of a block", () => {
    const plain = withControl(controls, block, "irontap");
    expect(lockedBy(controls, plain, "selects")).not.toBeNull();
    expect(lockedBy(controls, plain, "collides")).toBeNull();
    const door = withControl(controls, block, "tunneldoor");
    expect(lockedBy(controls, door, "collides")).not.toBeNull();
    expect(lockedBy(controls, door, "particles")).toBeNull();
    expect(lockedBy(controls, block, "collides")).not.toBeNull();
    expect(lockedBy(controls, block, "particles")).toBeNull();
  });
});

// Fails when the kind column drops a switch or shows the file kind.
describe("kindText", () => {
  it("shows C S P with a dash for each switch off", () => {
    expect(kindText(box("body", null))).toBe("C S P");
    expect(
      kindText(box("selection", null, undefined, [false, true, false])),
    ).toBe("- S -");
  });
});

// Fails when an open door's box draws as collision without the cell's open collides flag.
describe("drawKind", () => {
  const cell = {
    doors: [{ control: "tunneldoor", openCollides: true }],
  } as never;
  it("draws shut as body and open as body only when it collides", () => {
    expect(drawKind(box("door", "tunneldoor", "shut"), cell)).toBe("body");
    expect(drawKind(box("door", "tunneldoor", "open"), cell)).toBe("body");
    expect(
      drawKind(box("door", "tunneldoor", "open"), { doors: [] } as never),
    ).toBe("control");
    expect(drawKind(box("door", "tunneldoor", "opening"), cell)).toBe(
      "selection",
    );
  });
});

// Fails when a reach is counted on the wrong side of the cell.
describe("reaches", () => {
  it("names each face the box leaves the cell past", () => {
    expect(reaches([-7, 0, 0, 16, 16, 16])).toEqual([
      "reaches 7/16 past the west face",
    ]);
    expect(reaches([0, 0, 0, 16, 18, 16])).toEqual([
      "reaches 2/16 past the top face",
    ]);
    expect(reaches([0, 0, 0, 16, 16, 16])).toEqual([]);
  });
});
