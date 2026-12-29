// The behaviour of a part page's script: the panel of one state shows, the one
// the address names or else the one the page marks as finished (`data-open`, else the last), and a button swaps the graph between the
// part's own steps and the whole route. A graph wider than its frame scrolls sideways there, with a fade
// at each edge that has more and a hint under it. Without the script every panel and both graphs
// are in the page.

const PANELS = "section.state[data-state]";

function stateOfHash(hash: string): string {
  const raw = hash.replace(/^#/, "");
  try {
    return decodeURIComponent(raw);
  } catch {
    return raw;
  }
}

/**
 * Shows one state's panel and hides the others.
 *
 * @param root The page body.
 * @param hash The address's hash, `#id` or empty.
 * @returns The panel shown, or null when the page has no panels. A hash that names no state shows
 *   the panel the page's `.states` names in `data-open`, else the last one.
 */
export function showState(root: ParentNode, hash: string): HTMLElement | null {
  const panels = [...root.querySelectorAll<HTMLElement>(PANELS)];
  const last = panels[panels.length - 1];
  if (last === undefined) return null;
  const wanted = stateOfHash(hash);
  const marked = root.querySelector<HTMLElement>(".states[data-open]")?.dataset["open"];
  const open =
    panels.find((panel) => panel.dataset["state"] === wanted) ??
    panels.find((panel) => panel.dataset["state"] === marked) ??
    last;
  for (const panel of panels) panel.hidden = panel !== open;
  const id = open.dataset["state"] ?? "";
  for (const node of root.querySelectorAll<HTMLElement>(".gnode[href]")) {
    node.classList.toggle("open", node.getAttribute("href") === `#${id}`);
  }
  return open;
}

function markScroll(frame: HTMLElement): void {
  const scroller = frame.querySelector<HTMLElement>(".graphscroll");
  if (scroller === null) return;
  const wide = scroller.scrollWidth > scroller.clientWidth + 1;
  frame.classList.toggle("more-left", wide && scroller.scrollLeft > 1);
  frame.classList.toggle("more-right", wide && scroller.scrollLeft + scroller.clientWidth < scroller.scrollWidth - 1);
  const hint = frame.querySelector<HTMLElement>(".graphhint");
  if (hint !== null) hint.hidden = !wide;
}

/**
 * Wires the panels and the graph buttons of a page body.
 *
 * @param root The page body.
 * @param win The window whose address and `hashchange` choose the state.
 * @returns Removes the listeners.
 */
export function bindParts(root: HTMLElement, win: Window): () => void {
  const frames = [...root.querySelectorAll<HTMLElement>(".graphframe")];
  const mark = (): void => frames.forEach(markScroll);
  showState(root, win.location.hash);
  mark();
  const onHash = (): void => {
    const open = showState(root, win.location.hash);
    mark();
    if (open !== null && open.dataset["state"] === stateOfHash(win.location.hash)) open.scrollIntoView?.();
  };
  win.addEventListener("hashchange", onHash);
  win.addEventListener("resize", mark);

  const cleanups: (() => void)[] = [];
  for (const frame of frames) {
    const scroller = frame.querySelector<HTMLElement>(".graphscroll");
    if (scroller === null) continue;
    const onScroll = (): void => markScroll(frame);
    scroller.addEventListener("scroll", onScroll);
    cleanups.push(() => scroller.removeEventListener("scroll", onScroll));
  }
  for (const box of root.querySelectorAll<HTMLElement>(".graphbox")) {
    const button = box.querySelector<HTMLButtonElement>("button[data-whole]");
    if (button === null) continue;
    box.classList.add("js");
    button.hidden = false;
    const onClick = (): void => {
      const whole = box.classList.toggle("whole");
      button.textContent = (whole ? button.dataset["ownText"] : button.dataset["wholeText"]) ?? "";
      mark();
    };
    button.addEventListener("click", onClick);
    cleanups.push(() => button.removeEventListener("click", onClick));
  }
  return () => {
    win.removeEventListener("hashchange", onHash);
    win.removeEventListener("resize", mark);
    for (const cleanup of cleanups) cleanup();
  };
}
