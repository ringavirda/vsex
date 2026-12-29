import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { readFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { StrictMode } from "react";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { readDrawio, type PlantData, type PlantRecording } from "@exwiki/content";
import { Plant, tooltipAlign } from "@exwiki/content/plant";
import { Article } from "../src/components/Article.js";

// The content package's plant-workspace fixture: its "Starter setup" page and
// its 60 s recording (steady window 40-60 s, the steam run at 32 l/s from 3 s).
const workspace = path.resolve(
  path.dirname(fileURLToPath(import.meta.url)),
  "../../../packages/content/test/fixtures/plant-workspace/legacy"
);
const data: PlantData = {
  pipeline: 3,
  pictures: {},
  page: readDrawio(readFileSync(path.join(workspace, "docs/steelmaking.drawio"), "utf8")).pages[0]!,
  links: {
    boiler: { route: "/current/ppex/boilercornish/", title: "Cornish Boiler" },
    engine: { route: "/current/ppex/enginewatt/", title: "Watt Engine" }
  },
  recording: JSON.parse(
    readFileSync(
      path.join(workspace, "tests/Integration.Tests/Setups/Recordings/1.22/starter.json"),
      "utf8"
    )
  ) as PlantRecording
};

function preferReducedMotion(reduce: boolean): void {
  const answer = window.matchMedia("all");
  vi.stubGlobal("matchMedia", (query: string) => ({
    ...answer,
    media: query,
    matches: reduce && query.includes("prefers-reduced-motion: reduce")
  }));
}

let frames: ReturnType<typeof vi.fn>;

beforeEach(() => {
  frames = vi.fn(() => 1);
  vi.stubGlobal("requestAnimationFrame", frames);
  vi.stubGlobal("cancelAnimationFrame", vi.fn());
});

afterEach(() => {
  vi.unstubAllGlobals();
});

// An IntersectionObserver whose one observed element is put in and out of view by hand.
function stubIntersection() {
  const disconnect = vi.fn();
  let report: (entries: { isIntersecting: boolean }[]) => void = () => {};
  vi.stubGlobal(
    "IntersectionObserver",
    class {
      constructor(callback: typeof report) {
        report = callback;
      }
      observe() {}
      disconnect = disconnect;
    }
  );
  return { disconnect, show: (inView: boolean) => report([{ isIntersecting: inView }]) };
}

const slider = () => screen.getByRole("slider", { name: "Recorded time" });
const steamRun = () => screen.getByRole("group", { name: "steam" });

describe("the live Plant", () => {
  // Fails if focus on a run does not set the tooltip, the run is not described by it, or Escape and blur leave it up.
  it("shows a run's values in a tooltip on focus and hides it on Escape", () => {
    preferReducedMotion(true);
    render(<Plant data={data} />);

    act(() => steamRun().focus());

    const tip = screen.getByRole("tooltip");
    expect(tip).toHaveTextContent("flow: 32 l/s, steady 32 l/s");
    expect(steamRun()).toHaveAttribute("aria-describedby", tip.id);

    fireEvent.keyDown(document, { key: "Escape" });
    expect(screen.queryByRole("tooltip")).toBeNull();

    act(() => screen.getByRole("group", { name: "feed" }).focus());
    expect(screen.getByRole("tooltip")).toHaveTextContent("feed");
    act(() => screen.getByRole("group", { name: "feed" }).blur());
    expect(screen.queryByRole("tooltip")).toBeNull();
  });

  // Fails if hovering a box shows nothing, the tooltip is not titled by the box's page, or it outlasts the pointer.
  it("shows a linked box's page title and state on hover", () => {
    preferReducedMotion(true);
    render(<Plant data={data} />);

    fireEvent.mouseEnter(screen.getByRole("link", { name: "Boiler, Cornish Boiler page" }));

    expect(screen.getByRole("tooltip")).toHaveTextContent("Cornish Boiler");
    expect(screen.getByRole("tooltip")).toHaveTextContent("state: boiling");

    fireEvent.mouseLeave(screen.getByRole("link", { name: "Boiler, Cornish Boiler page" }));
    expect(screen.queryByRole("tooltip")).toBeNull();
  });

  // Fails if leaving a box for its own tooltip hides the tooltip (the relatedTarget check removed).
  it("keeps the tooltip while the pointer moves onto it", () => {
    preferReducedMotion(true);
    render(<Plant data={data} />);
    const boiler = screen.getByRole("link", { name: "Boiler, Cornish Boiler page" });

    fireEvent.mouseEnter(boiler);
    const tip = screen.getByRole("tooltip");
    fireEvent.mouseLeave(boiler, { relatedTarget: tip });
    expect(screen.getByRole("tooltip")).toHaveTextContent("Cornish Boiler");

    fireEvent.mouseLeave(tip);
    expect(screen.queryByRole("tooltip")).toBeNull();
  });

  // Fails if a tooltip near a side of the drawing is centred on its anchor (the side branches removed).
  it("aligns a tooltip near a side of the drawing to that side", () => {
    expect(tooltipAlign(0.1)).toBe("start");
    expect(tooltipAlign(0.5)).toBe("middle");
    expect(tooltipAlign(0.9)).toBe("end");

    preferReducedMotion(true);
    render(<Plant data={data} />);
    fireEvent.mouseEnter(screen.getByRole("link", { name: "Boiler, Cornish Boiler page" }));
    expect(screen.getByRole("tooltip")).toHaveAttribute("data-align", "start");
    fireEvent.mouseEnter(screen.getByRole("link", { name: "Engine, Watt Engine page" }));
    expect(screen.getByRole("tooltip")).toHaveAttribute("data-align", "middle");
  });

  // Fails if the slider does not move the second the tooltip reads, or the steady mean stays outside the window.
  it("reads the values at the slider's second", () => {
    preferReducedMotion(true);
    render(<Plant data={data} />);
    act(() => steamRun().focus());

    fireEvent.change(slider(), { target: { value: "1" } });

    expect(slider()).toHaveAttribute("aria-valuetext", "1 s");
    expect(screen.getByRole("tooltip")).toHaveTextContent("flow: 0 l/s");
    expect(screen.getByRole("tooltip")).not.toHaveTextContent("steady");
  });

  // Fails if a card's state line is not read at the slider's second.
  it("reads each card's state line at the slider's second", () => {
    preferReducedMotion(true);
    const { container } = render(<Plant data={data} />);
    const boilerState = () =>
      container.querySelector('a[href="/current/ppex/boilercornish/"] .plant-state');

    expect(boilerState()).toHaveTextContent("boiling, 3.1 atm");
    fireEvent.change(slider(), { target: { value: "1" } });
    expect(boilerState()).toHaveTextContent("heating, 0 atm");
  });

  // Fails if a run's rate is read at any second but the slider's (the last, say), or not at the recording's 2 decimals of l/s.
  it("draws each run's rate at the slider's second", () => {
    preferReducedMotion(true);
    const steam = data.recording.runs["steam"]!;
    const changing: PlantData = {
      ...data,
      recording: {
        ...data.recording,
        runs: {
          ...data.recording.runs,
          steam: { ...steam, series: { ...steam.series, flow: [[0, 0], [3, 32], [50, 30.25]] } }
        }
      }
    };
    const { container } = render(<Plant data={changing} />);
    const rate = () => container.querySelector('.plant-rate[data-run="run:steam"]');

    expect(rate()).toHaveTextContent("30.25 l/s");
    fireEvent.change(slider(), { target: { value: "10" } });
    expect(rate()).toHaveTextContent("32 l/s");
  });

  // Fails if a run at zero flow still draws its rate, as "0 l/s".
  it("draws no rate for a run at zero flow", () => {
    preferReducedMotion(true);
    const { container } = render(<Plant data={data} />);

    fireEvent.change(slider(), { target: { value: "1" } });
    expect(container.querySelector('.plant-rate[data-run="run:steam"]')).toBeNull();
    expect(container.querySelector('.plant-rate[data-run="run:feed"]')).toHaveTextContent("2 l/s");
  });

  // Fails if reduced motion is ignored: the figure would open at second 0 and play.
  it("opens at the last second under reduced motion and schedules no animation frame", () => {
    preferReducedMotion(true);
    render(<Plant data={data} />);

    expect(slider()).toHaveValue("60");
    expect(slider()).toHaveAttribute("aria-valuetext", "1 min 0 s");
    expect(screen.getByRole("button", { name: "Play" })).toBeEnabled();
    expect(frames).not.toHaveBeenCalled();
  });

  // Fails if a figure in view does not start playing from second 0 on frames.
  it("plays from second 0 the first time it is in view", () => {
    preferReducedMotion(false);
    render(<Plant data={data} />);

    expect(slider()).toHaveValue("0");
    expect(screen.getByRole("button", { name: "Pause" })).toBeInTheDocument();
    expect(frames).toHaveBeenCalled();
  });

  // Fails if the figure plays before it is in view, or keeps its observer once unmounted.
  it("waits until it is in view to play", () => {
    preferReducedMotion(false);
    const view = stubIntersection();
    const { unmount } = render(<Plant data={data} />);

    expect(screen.getByRole("button", { name: "Play" })).toBeInTheDocument();
    expect(frames).not.toHaveBeenCalled();

    act(() => view.show(true));
    expect(screen.getByRole("button", { name: "Pause" })).toBeInTheDocument();
    expect(frames).toHaveBeenCalled();

    unmount();
    expect(view.disconnect).toHaveBeenCalled();
  });

  // Fails if the frames keep running while the tab is hidden.
  it("stops its frames while the tab is hidden", () => {
    preferReducedMotion(false);
    const cancel = vi.fn();
    vi.stubGlobal("cancelAnimationFrame", cancel);
    render(<Plant data={data} />);
    expect(frames).toHaveBeenCalled();

    Object.defineProperty(document, "visibilityState", { value: "hidden", configurable: true });
    try {
      act(() => {
        document.dispatchEvent(new Event("visibilitychange"));
      });
      expect(cancel).toHaveBeenCalled();
    } finally {
      delete (document as { visibilityState?: string }).visibilityState;
    }
  });

  // Fails if a frame does not advance the playback by the real time since the last one.
  it("advances thirty recorded seconds per real second of frames", () => {
    preferReducedMotion(false);
    render(<Plant data={data} />);
    const step = frames.mock.calls.at(-1)![0] as FrameRequestCallback;

    act(() => step(1000));
    act(() => (frames.mock.calls.at(-1)![0] as FrameRequestCallback)(1100));

    expect(slider()).toHaveValue("3");
  });

  // Fails if Play under reduced motion does not run the playback.
  it("plays on Play under reduced motion", () => {
    preferReducedMotion(true);
    render(<Plant data={data} />);

    fireEvent.click(screen.getByRole("button", { name: "Play" }));

    expect(slider()).toHaveValue("0");
    expect(frames).toHaveBeenCalled();
  });

  // Fails if runs take the tab order before boxes, or boxes leave top-to-bottom order.
  it("takes the tab order boxes first, then runs, each top to bottom", () => {
    preferReducedMotion(true);
    const { container } = render(<Plant data={data} />);

    const order = [...container.querySelectorAll("a[href], [tabindex='0']")].map((element) =>
      element.getAttribute("aria-label")
    );
    expect(order).toEqual(["Chimney", "Boiler, Cornish Boiler page", "Engine, Watt Engine page", "boiler", "steam", "feed"]);
  });

  // Fails if the figure is not marked ready after the first commit, or keeps the mark once unmounted.
  it("marks its figure ready while mounted", () => {
    preferReducedMotion(true);
    const figure = document.createElement("figure");
    figure.className = "plant";
    document.body.append(figure);

    const { unmount } = render(<Plant data={data} />, { container: figure });
    expect(figure).toHaveAttribute("data-ready", "true");

    unmount();
    expect(figure).not.toHaveAttribute("data-ready");
    figure.remove();
  });

  // Fails if unmounting leaves the visibility or Escape listener on the document.
  it("removes its document listeners on unmount", () => {
    preferReducedMotion(true);
    const removed = vi.spyOn(document, "removeEventListener");
    const { unmount } = render(<Plant data={data} />);
    act(() => steamRun().focus());

    unmount();

    const types = removed.mock.calls.map(([type]) => type);
    expect(types).toContain("visibilitychange");
    expect(types).toContain("keydown");
    removed.mockRestore();
  });
});

// A page's figure as the plant directive writes it, its static frame a stand-in.
const figureHtml =
  '<figure class="plant" data-plant="/plants/abc/starter-setup.json" data-export="starter-setup">' +
  '<div class="plant-frame"><p>static frame</p></div>' +
  "<figcaption>Starter setup.</figcaption>" +
  "</figure>";

// A fetch answering every request with the fixture data after a turn, abort or no
// abort (its answer already on the way when the abort lands), or failing outright.
function stubFetch(answer: "ok" | "error status" | "network error") {
  const fetch = vi.fn(
    (_url: string, _init?: RequestInit) =>
      new Promise((resolve, reject) => {
        setTimeout(() => {
          if (answer === "network error") reject(new TypeError("Failed to fetch"));
          else resolve({ ok: answer === "ok", json: () => Promise.resolve(data) });
        }, 0);
      })
  );
  vi.stubGlobal("fetch", fetch);
  return fetch;
}

describe("the mounted Plant", () => {
  // Fails if an aborted fetch still mounts (React reports a second root on the frame), the
  // live Plant never replaces the static frame, or unmounting leaves the Plant in the frame.
  it("replaces the static frame under StrictMode and empties it on unmount", async () => {
    preferReducedMotion(true);
    const fetch = stubFetch("ok");
    const errors = vi.spyOn(console, "error");
    const { container, unmount } = render(
      <StrictMode>
        <Article html={figureHtml} />
      </StrictMode>
    );
    const figure = container.querySelector("figure.plant")!;
    const frame = figure.querySelector(".plant-frame")!;

    await waitFor(() => expect(figure).toHaveAttribute("data-ready", "true"));
    await new Promise((resolve) => setTimeout(resolve, 10));

    expect(fetch).toHaveBeenCalledWith("/plants/abc/starter-setup.json", expect.anything());
    expect(frame.querySelectorAll("svg")).toHaveLength(1);
    expect(frame).not.toHaveTextContent("static frame");
    expect(
      within(frame as HTMLElement).getByRole("link", { name: "Boiler, Cornish Boiler page" })
    ).toHaveAttribute("href", "/current/ppex/boilercornish/");

    unmount();
    await waitFor(() => expect(frame.childNodes).toHaveLength(0));
    expect(errors).not.toHaveBeenCalled();
    errors.mockRestore();
  });

  // Fails if a data file answering with an error status is mounted anyway.
  it("keeps the static frame when the data file answers an error", async () => {
    preferReducedMotion(true);
    const fetch = stubFetch("error status");
    const { container } = render(<Article html={figureHtml} />);

    await waitFor(() => expect(fetch).toHaveBeenCalled());
    await new Promise((resolve) => setTimeout(resolve, 10));

    expect(container.querySelector(".plant-frame")).toHaveTextContent("static frame");
    expect(container.querySelector("figure.plant")).not.toHaveAttribute("data-ready");
  });

  // Fails if a fetch that rejects goes unhandled (the catch removed).
  it("keeps the static frame when the fetch fails", async () => {
    preferReducedMotion(true);
    const fetch = stubFetch("network error");
    const { container } = render(<Article html={figureHtml} />);

    await waitFor(() => expect(fetch).toHaveBeenCalled());
    await new Promise((resolve) => setTimeout(resolve, 10));

    expect(container.querySelector(".plant-frame")).toHaveTextContent("static frame");
  });

  // Fails if a figure without a frame or without a data path is fetched for (either guard removed).
  it("leaves a figure missing its frame or its data path alone", async () => {
    const fetch = stubFetch("ok");
    render(
      <Article
        html={
          '<figure class="plant" data-plant="/plants/abc/no-frame.json"><p>no frame</p></figure>' +
          '<figure class="plant"><div class="plant-frame"><p>no data path</p></div></figure>'
        }
      />
    );

    await new Promise((resolve) => setTimeout(resolve, 10));

    expect(fetch).not.toHaveBeenCalled();
  });
});

describe("an iiex figure", () => {
  // Fails if the figure reads an iiex recording in the recorded units.
  it("prints its rates in the units a player reads", () => {
    const own: PlantData = { ...data, recording: { ...data.recording, mods: { iiex: "0.7.0" } } };
    const view = render(<Plant data={own} placeholder />);

    expect(view.container.textContent).toContain("32 L/s");
    expect(view.container.textContent).toContain("213 kPa");
    expect(view.container.textContent).not.toContain("32 l/s");
    view.unmount();
    expect(render(<Plant data={data} placeholder />).container.textContent).toContain("32 l/s");
  });
});
