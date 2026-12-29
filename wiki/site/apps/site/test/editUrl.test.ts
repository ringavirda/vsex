import { describe, expect, it } from "vitest";
import { editUrl } from "../src/editUrl.js";

describe("editUrl", () => {
  it("names the repository for a path under lib/, mods/ and wiki/", () => {
    for (const source of ["lib/README.md", "mods/iiex/assets/iiex/lang/en.json", "wiki/pages/iiex/Home.md"]) {
      expect(editUrl(source)).toBe(`https://github.com/ringavirda/vsex/blob/main/${source}`);
    }
  });

  it("names exmods-legacy's repository for a path under legacy/", () => {
    expect(editUrl("legacy/wiki/smex/structures/smokestack-intake.md")).toBe(
      "https://github.com/ringavirda/exmods-legacy/blob/main/wiki/smex/structures/smokestack-intake.md"
    );
  });

  it("is null for a path outside the known trees", () => {
    expect(editUrl("tools/shapes/README.md")).toBe(null);
  });
});
