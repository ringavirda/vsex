const KEYS: [string, string][] = [
  ["Arrows", "move the box on the ground, camera-relative, 1/16"],
  ["PageUp / PageDown", "move the box up / down"],
  ["Shift + any of the above", "step 4/16"],
  ["Alt + arrow / PageUp / PageDown", "grow the box on that side"],
  ["Alt + Shift + same", "shrink the box on that side"],
  ["Tab / Shift+Tab", "next / previous box in the cell"],
  ["Alt + click", "next box under the cursor"],
  ["Esc", "clear the box; again, shrink the cell set to one cell"],
  ["N", "add a box to the chosen cells"],
  ["Del", "delete the box"],
  ["Shift + Del", "clear the chosen cells (asks)"],
  ["Ctrl+C / Ctrl+V", "copy box or cell / paste into the chosen cells"],
  ["[ / ]", "layer down / up in the map"],
  ["F / Home", "frame the box or cell / frame the block"],
  ["M, C, B, G", "mesh mode, cut above layer, cell borders, move arrows"],
  ["A", "edit boxes or faces; in Faces a click turns a face on or off"],
  ["Ctrl+Z, Ctrl+Y or Ctrl+Shift+Z", "undo, redo"],
  ["Ctrl+S", "save"],
  ["?", "this list"],
];

/** The keyboard map laid over the view. */
export function KeysList({ onClose }: { onClose(): void }) {
  return (
    <div className="over" id="keyslist" onClick={onClose}>
      <h2>Keys</h2>
      <table>
        <tbody>
          {KEYS.map(([k, d]) => (
            <tr key={k}>
              <td>
                <kbd>{k}</kbd>
              </td>
              <td>{d}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <div className="muted small">
        Mouse: left picks and drags handles; middle rotates; right pans; wheel
        zooms. Keys are ignored while a field has focus, except Ctrl+S, Ctrl+Z
        and Ctrl+Y.
      </div>
    </div>
  );
}
