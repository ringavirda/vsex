import { describe, expect, it } from "vitest";
import { makesGroups, type GroupPage } from "../src/kinds/makesGroups.js";
import type { Family } from "../src/catalogue.js";
import type { RenderContext } from "../src/naming.js";
import type { RouteStep } from "../src/routes.js";

const family = (code: string): Family => ({ domain: "a", code, variants: [{ code, name: code }], patterns: [] }) as unknown as Family;
const families = ["lathe", "shear", "cam", "pattern", "bush", "beam"].map(family);
const page = (title: string, at: number, thing = false): GroupPage => ({ title, thing, families: [families[at]!] });
const pages = [page("Lathe", 0, true), page("Shear", 1, true), page("Cam", 2), page("Pattern", 3), page("Bush", 4), page("Beam", 5)];
const step = (makes: string, ...takes: string[]): RouteStep =>
  ({ id: makes, makes: { code: makes, count: 1 }, takes: takes.map((code) => ({ code, count: 1 })), mode: "hand" });
const groupOf = makesGroups(
  [step("a:cam", "a:pattern"), step("a:lathe", "a:cam", "a:bush"), step("a:shear", "a:bush")],
  pages,
  { catalogue: { families } } as unknown as RenderContext
);

describe("the group a made thing's row folds under", () => {
  // Fails if a machine's own block is filed under something it goes into.
  it("is the machine that holds it", () => {
    expect(groupOf("a:lathe")).toBe("Lathe");
  });

  // Fails if only a direct take counts.
  it("is the one machine it goes into, through further steps", () => {
    expect(groupOf("a:cam")).toBe("Lathe");
    expect(groupOf("a:pattern")).toBe("Lathe");
  });

  // Fails if a part of two machines is filed under one, or a part of none under nothing.
  it("is its own page for a part of several machines or of none", () => {
    expect(groupOf("a:bush")).toBe("Bush");
    expect(groupOf("a:beam")).toBe("Beam");
  });
});
