import { describe, expect, it } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { Article, fitted } from "../src/components/Article.js";

const html =
  '<figure class="block-render">' +
  '<img class="render-iso" src="/renders/abc/core-iso.png" alt="Furnace Core, isometric"/>' +
  "<figcaption>The north variant.</figcaption>" +
  "</figure>" +
  '<p><img src="/loose.png" alt="Not in a figure"/></p>';

describe("the enlarged image", () => {
  it("opens an overlay on the image a click landed on", () => {
    render(<Article html={html} />);

    fireEvent.click(screen.getByAltText("Furnace Core, isometric"));

    const overlay = screen.getByRole("dialog");
    expect(within(overlay).getByAltText("Furnace Core, isometric")).toHaveAttribute(
      "src",
      "/renders/abc/core-iso.png"
    );
    expect(overlay).toHaveTextContent("Furnace Core, isometric");
  });

  it("enlarges the source the browser chose for a picture, not the img's own src", () => {
    render(
      <Article
        html={
          '<figure class="schematic shape"><picture class="shape-anim">' +
          '<source media="(prefers-reduced-motion: reduce)" srcset="/renders/abc/mill-first.png"/>' +
          '<img src="/renders/abc/mill.webp" alt="Mill, cycle"/></picture></figure>'
        }
      />
    );
    const image = screen.getByAltText("Mill, cycle");
    Object.defineProperty(image, "currentSrc", { value: "/renders/abc/mill-first.png" });

    fireEvent.click(image);

    expect(within(screen.getByRole("dialog")).getByAltText("Mill, cycle")).toHaveAttribute(
      "src",
      "/renders/abc/mill-first.png"
    );
  });

  it("closes on Escape and gives the focus back to the image", () => {
    render(<Article html={html} />);
    const image = screen.getByAltText("Furnace Core, isometric");

    fireEvent.click(image);
    expect(screen.queryByRole("dialog")).not.toBeNull();

    fireEvent.keyDown(document, { key: "Escape" });

    expect(screen.queryByRole("dialog")).toBeNull();
    expect(document.activeElement).toBe(image);
  });

  it("takes the tab order on a figure image and leaves a loose one alone", () => {
    render(<Article html={html} />);

    expect(screen.getByAltText("Furnace Core, isometric")).toHaveAttribute("tabindex", "0");
    expect(screen.getByAltText("Not in a figure")).not.toHaveAttribute("tabindex");
  });

  it("opens on Enter and closes on a click on the overlay", () => {
    render(<Article html={html} />);

    fireEvent.keyDown(screen.getByAltText("Furnace Core, isometric"), { key: "Enter" });
    const overlay = screen.getByRole("dialog");
    expect(overlay).not.toBeNull();

    fireEvent.click(overlay);
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("fits an image to the viewport, never past its own size unless it is small", () => {
    const view = { width: 1000, height: 1000 };

    // Larger than the viewport: down to the 96%/92% bounds.
    expect(fitted({ width: 4000, height: 2000 }, view)).toEqual({ width: 960, height: 480 });
    // Between 60% and the bounds: its own size.
    expect(fitted({ width: 700, height: 700 }, view)).toEqual({ width: 700, height: 700 });
    // Under 60% both ways: up to 60%.
    expect(fitted({ width: 200, height: 100 }, view)).toEqual({ width: 600, height: 300 });
    // Unloaded, so the stylesheet's own bounds stand.
    expect(fitted({ width: 0, height: 0 }, view)).toBe(null);
  });
});
