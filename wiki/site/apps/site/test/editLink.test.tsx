import { describe, expect, it } from "vitest";
import { render, screen } from "@testing-library/react";
import { Article } from "../src/components/Article.js";

describe("the edit link", () => {
  it("points at the GitHub blob URL for a known source", () => {
    render(<Article html="<p>hi</p>" source="lib/README.md" />);

    expect(screen.getByRole("link", { name: "Edit this page" })).toHaveAttribute(
      "href",
      "https://github.com/ringavirda/vsex/blob/main/lib/README.md"
    );
  });

  it("renders nothing when the page carries no source", () => {
    render(<Article html="<p>hi</p>" />);

    expect(screen.queryByRole("link", { name: "Edit this page" })).toBeNull();
  });
});
