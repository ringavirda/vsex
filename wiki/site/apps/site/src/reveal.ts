/**
 * Opens every folded group around the element an address names and brings it into view.
 *
 * @param doc The document.
 * @param hash The address's hash, `#id` or empty. A hash that names no element does nothing.
 */
export function revealHash(doc: Document, hash: string): void {
  let id = hash.replace(/^#/, "");
  try {
    id = decodeURIComponent(id);
  } catch {
    // A malformed escape names the id as written.
  }
  const target = id === "" ? null : doc.getElementById(id);
  if (target === null) return;
  for (let node: Element | null = target; node !== null; node = node.parentElement) {
    if (node instanceof HTMLDetailsElement) node.open = true;
  }
  target.scrollIntoView?.();
}
