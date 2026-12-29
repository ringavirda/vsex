import { describe, expect, it } from "vitest";
import {
  alternatives,
  isEmptySpace,
  isExactSelector,
  matchesSelector,
  takeSelectorWarnings
} from "../src/selectors.js";

describe("matchesSelector", () => {
  it("matches a full code exactly, domain included", () => {
    expect(matchesSelector("smex:hopperbell", "smex:hopperbell")).toBe(true);
    expect(matchesSelector("smex:hopperbell", "smex:hopperbellx")).toBe(false);
    expect(matchesSelector("smex:hopperbell", "siex:hopperbell")).toBe(false);
  });

  it("lets a * stand for any run of characters", () => {
    expect(matchesSelector("game:refractorybricks-good-tier*", "game:refractorybricks-good-tier3")).toBe(true);
    expect(matchesSelector("iiex:furnace-blastcore-*-n", "iiex:furnace-blastcore-tier2-n")).toBe(true);
    expect(matchesSelector("iiex:furnace-blastcore-*-n", "iiex:furnace-blastcore-tier2-e")).toBe(false);
  });

  it("takes any domain when the selector names none", () => {
    expect(matchesSelector("@(air|coalpile)", "game:coalpile")).toBe(true);
    expect(matchesSelector("@(air|coalpile)", "iiex:coalpile")).toBe(true);
  });

  it("treats an alternative as a regex fragment", () => {
    const selector = "*:@(air|coalpile|hearthmetal-.*)";
    expect(matchesSelector(selector, "iiex:hearthmetal-iron")).toBe(true);
    expect(matchesSelector(selector, "iiex:hearthmetal")).toBe(false);
    expect(matchesSelector(selector, "game:air")).toBe(true);
  });

  it("lets an alternative carry its own domain", () => {
    expect(alternatives("smex:@(a|ppex:b)")).toEqual([
      { domain: "smex", path: "a", isRegex: true },
      { domain: "ppex", path: "b", isRegex: true }
    ]);
    expect(matchesSelector("smex:@(a|ppex:b)", "ppex:b")).toBe(true);
    expect(matchesSelector("smex:@(a|ppex:b)", "smex:b")).toBe(false);
  });

  it("keeps a prefix and a suffix around the alternatives", () => {
    expect(matchesSelector("game:@(clay|slag)brick-good", "game:slagbrick-good")).toBe(true);
    expect(matchesSelector("game:@(clay|slag)brick-good", "game:slagbrick-poor")).toBe(false);
  });

  it("splits a nested alternative list at its balanced closing parenthesis", () => {
    const selector = "game:@(claybricks-(good-fire|clinkerrough)|brickcourse-.*)";
    expect(matchesSelector(selector, "game:claybricks-good-fire")).toBe(true);
    expect(matchesSelector(selector, "game:claybricks-clinkerrough")).toBe(true);
    expect(matchesSelector(selector, "game:brickcourse-plain")).toBe(true);
    expect(matchesSelector(selector, "game:claybricks-plain")).toBe(false);
  });
});

describe("takeSelectorWarnings", () => {
  it("names a selector whose branch is no valid pattern, once, and clears the list", () => {
    takeSelectorWarnings();
    const selector = "game:@(clinkerrough|[unclosed)";

    expect(matchesSelector(selector, "game:clinkerrough")).toBe(true);
    expect(matchesSelector(selector, "game:unclosed")).toBe(false);

    const warnings = takeSelectorWarnings();
    expect(warnings).toHaveLength(1);
    expect(warnings[0]).toContain(selector);
    expect(takeSelectorWarnings()).toEqual([]);
  });
});

describe("isExactSelector", () => {
  it("is true only for one code with no wildcard and no alternatives", () => {
    expect(isExactSelector("exlib:structurefiller")).toBe(true);
    expect(isExactSelector("smex:blastfurnacedoor*")).toBe(false);
    expect(isExactSelector("@(air|coalpile)")).toBe(false);
  });
});

describe("isEmptySpace", () => {
  it("names the cells the game fills without a blocktype", () => {
    expect(isEmptySpace("game:air")).toBe(true);
    expect(isEmptySpace("game:air*")).toBe(true);
    expect(isEmptySpace("@(air|coalpile)")).toBe(true);
    expect(isEmptySpace("*:@(air|coalpile|furnace-chargepile)")).toBe(true);
    expect(isEmptySpace("game:multiblock-monolithic-0-p1-0")).toBe(true);
    expect(isEmptySpace("exlib:structurefiller")).toBe(true);
    expect(isEmptySpace("iiex:structurefiller")).toBe(true);
  });

  it("leaves a real block alone, including one whose domain is not the game's", () => {
    expect(isEmptySpace("game:refractorybricks-good-tier*")).toBe(false);
    expect(isEmptySpace("exlib:structurefillerpost")).toBe(false);
    expect(isEmptySpace("iiex:@(handmill-stone|furnacecore-tier1)")).toBe(false);
  });
});
