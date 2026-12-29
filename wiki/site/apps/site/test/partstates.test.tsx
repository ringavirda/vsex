import { afterEach, describe, expect, it } from "vitest";
import { act, fireEvent, render, screen } from "@testing-library/react";
import { Article } from "../src/components/Article.js";

const html =
  '<section class="graphbox"><div class="graphhead"><h2>How it is made</h2>' +
  '<button type="button" class="btn" data-whole hidden data-whole-text="Show the whole route" data-own-text="Show only its own steps">Show the whole route</button></div>' +
  '<div class="graphview" data-view="own"><a class="gnode gitem gstate" data-code="a" href="#rivet">Rivet</a>' +
  '<a class="gnode gitem gstate" data-code="b" href="#fastener">Fastener</a></div>' +
  '<div class="graphview" data-view="whole">whole</div></section>' +
  '<div class="states">' +
  '<section class="state" data-state="rivet"><h2 id="rivet">Rivet</h2></section>' +
  '<section class="state" data-state="fastener"><h2 id="fastener">Fastener</h2></section></div>';

const panel = (name: string): HTMLElement =>
  screen.getByRole("heading", { name, hidden: true }).closest("section") as HTMLElement;

afterEach(() => {
  window.location.hash = "";
});

describe("a part page's script", () => {
  // Fails if the page opens on its first state instead of the last, or hides none.
  it("opens the last state when the address names none", () => {
    render(<Article html={html} />);
    expect(panel("Fastener")).not.toHaveAttribute("hidden");
    expect(panel("Rivet")).toHaveAttribute("hidden");
  });

  // Fails if the address on load is ignored.
  it("opens the state the address names", () => {
    window.location.hash = "#rivet";
    render(<Article html={html} />);
    expect(panel("Rivet")).not.toHaveAttribute("hidden");
    expect(panel("Fastener")).toHaveAttribute("hidden");
  });

  // Fails if a link to a state does not open its panel, or leaves the node of the old one marked.
  it("opens a state when the address changes to it", () => {
    render(<Article html={html} />);
    act(() => {
      window.location.hash = "#rivet";
      window.dispatchEvent(new HashChangeEvent("hashchange"));
    });
    expect(panel("Rivet")).not.toHaveAttribute("hidden");
    expect(panel("Fastener")).toHaveAttribute("hidden");
    expect(screen.getByText("Rivet", { selector: "a" })).toHaveClass("open");
    expect(screen.getByText("Fastener", { selector: "a" })).not.toHaveClass("open");
  });

  // Fails if the page's marked finished state is ignored for the last one.
  it("opens the state the page marks as finished when the address names none", () => {
    render(<Article html={html.replace('<div class="states">', '<div class="states" data-open="rivet">')} />);
    expect(panel("Rivet")).not.toHaveAttribute("hidden");
    expect(panel("Fastener")).toHaveAttribute("hidden");
  });

  // Fails if a hash that is no state hides every panel.
  it("shows the last state for a hash that names none", () => {
    window.location.hash = "#how-it-is-made";
    render(<Article html={html} />);
    expect(panel("Fastener")).not.toHaveAttribute("hidden");
  });

  // Fails if the button stays hidden, does not swap the views or does not swap its label.
  it("swaps the graph by the button", () => {
    const { container } = render(<Article html={html} />);
    const button = screen.getByRole("button", { name: "Show the whole route" });
    const box = container.querySelector(".graphbox")!;
    expect(box).toHaveClass("js");
    expect(box).not.toHaveClass("whole");
    fireEvent.click(button);
    expect(box).toHaveClass("whole");
    expect(button).toHaveTextContent("Show only its own steps");
    fireEvent.click(button);
    expect(box).not.toHaveClass("whole");
    expect(button).toHaveTextContent("Show the whole route");
  });

  // Fails if the effect touches a page with no panels or no graph.
  it("leaves a page with no panels alone", () => {
    render(<Article html="<p>Plain.</p>" />);
    expect(screen.getByText("Plain.")).toBeInTheDocument();
  });
});

describe("a graph wider than its frame", () => {
  const framed =
    '<div class="graphframe"><div class="graphscroll"><div class="graph"></div></div><p class="graphhint" hidden>Scroll sideways</p></div>';
  const sized = (scroller: HTMLElement, wide: number, client: number): void => {
    Object.defineProperty(scroller, "scrollWidth", { configurable: true, value: wide });
    Object.defineProperty(scroller, "clientWidth", { configurable: true, value: client });
  };

  // Fails if the hint stays hidden for a graph that scrolls, or shows for one that fits.
  it("shows the hint only when it scrolls", () => {
    const { container } = render(<Article html={framed + framed} />);
    const [fits, wide] = [...container.querySelectorAll<HTMLElement>(".graphscroll")] as [HTMLElement, HTMLElement];
    sized(fits, 300, 300);
    sized(wide, 600, 300);
    act(() => {
      window.dispatchEvent(new Event("resize"));
    });
    const hints = [...container.querySelectorAll<HTMLElement>(".graphhint")];
    expect(hints[0]).toHaveAttribute("hidden");
    expect(hints[1]).not.toHaveAttribute("hidden");
  });

  // Fails if the fade marks an edge with nothing more behind it, or none that has.
  it("fades the edge that has more", () => {
    const { container } = render(<Article html={framed} />);
    const scroller = container.querySelector<HTMLElement>(".graphscroll")!;
    const frame = container.querySelector<HTMLElement>(".graphframe")!;
    sized(scroller, 600, 300);
    scroller.scrollLeft = 0;
    fireEvent.scroll(scroller);
    expect(frame).toHaveClass("more-right");
    expect(frame).not.toHaveClass("more-left");
    scroller.scrollLeft = 300;
    fireEvent.scroll(scroller);
    expect(frame).toHaveClass("more-left");
    expect(frame).not.toHaveClass("more-right");
  });
});
