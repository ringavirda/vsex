import { describe, expect, it } from "vitest";
import { addBox, faceName, setDoes, setFace, setUntil } from "./ops";

describe("op payloads", () => {
  it("names the min face of an axis x1, y1, z1 and the max face x2, y2, z2", () => {
    expect([0, 1, 2].map((a) => faceName(a as 0 | 1 | 2, false))).toEqual([
      "x1",
      "y1",
      "z1",
    ]);
    expect([0, 1, 2].map((a) => faceName(a as 0 | 1 | 2, true))).toEqual([
      "x2",
      "y2",
      "z2",
    ]);
  });

  it("builds setFace with the uid, the face and the value", () => {
    expect(setFace("1,0,0/3", "z2", 5)).toEqual({
      op: "setFace",
      args: { uid: "1,0,0/3", face: "z2", value: 5 },
    });
  });

  it("leaves the control and leaf out of an add that names none", () => {
    expect(
      addBox([0, 1, 0], "body", [0, 0, 0, 16, 16, 16], null, null),
    ).toEqual({
      op: "addBox",
      args: { cell: [0, 1, 0], kind: "body", box: [0, 0, 0, 16, 16, 16] },
    });
  });

  // Fails when the switches are sent in another order or the control is sent although the role is kept.
  it("sends the three switches, and the control and leaf only when asked", () => {
    expect(setDoes("0,0,0/1", true, false, true)).toEqual({
      op: "setDoes",
      args: { uid: "0,0,0/1", collides: true, selects: false, particles: true },
    });
    expect(
      setDoes("0,0,0/1", true, true, false, { control: "d", leaf: "shut" })
        .args,
    ).toMatchObject({ control: "d", leaf: "shut", particles: false });
  });

  // Fails when the stage or the null of a box that stays is left out of the arguments.
  it("sends the stage a box is gone from, null for one that stays", () => {
    expect(setUntil("0,0,0/1", 3)).toEqual({
      op: "setUntil",
      args: { uid: "0,0,0/1", until: 3 },
    });
    expect(setUntil("0,0,0/1", null).args).toEqual({
      uid: "0,0,0/1",
      until: null,
    });
  });
});
