// The markup of a captioned picture inside a page body. The image path is read
// by the image step like any other `images/` path; the caption is markdown, so
// a citation in it becomes a link.

const escapeAttribute = (text: string): string =>
  text.replace(/&/g, "&amp;").replace(/"/g, "&quot;").replace(/</g, "&lt;");

// A `<figure class="className">`, each part separated by a blank line so the
// caption is parsed as markdown. An empty caption leaves out the `figcaption`.
export function figureMarkup(className: string, image: string, alt: string, caption: string): string {
  const lines = [
    `<figure class="${className}">`,
    `<img src="${escapeAttribute(image)}" alt="${escapeAttribute(alt)}">`,
    ...(caption.trim() === "" ? [] : ["<figcaption>", caption.trim(), "</figcaption>"]),
    "</figure>"
  ];
  return lines.join("\n\n");
}

// One cell of a pipe table: a pipe is escaped and a line break becomes a space.
export const tableCell = (text: string): string => text.replace(/\s*\n\s*/g, " ").replace(/\|/g, "\\|").trim();
