import { describe, expect, it } from "vitest";
import { STRINGS } from "../src/strings.js";

describe("STRINGS", () => {
  it("carries a title and blurb for every section", () => {
    expect(STRINGS.sections.modders.title).toBe("For modders");
    expect(STRINGS.sections.preview.note).toContain("in development");
  });

  it("carries the group titles the sidebar and the generated cards share", () => {
    expect(STRINGS.groups.mechanics).toBe("Mechanics");
    expect(STRINGS.groups.partOf).toBe("Part of");
  });

  it("carries the site's UI labels", () => {
    expect(STRINGS.ui.editPage).toBe("Edit this page");
    expect(STRINGS.ui.showAll).toBe("Show all");
  });
});
