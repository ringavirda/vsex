import { readFile } from "node:fs/promises";
import path from "node:path";

// Reads a written index.json or section.json and puts each page's text back
// from the text/<slug>.html the build wrote beside it.
export async function readBuilt(file: string): Promise<unknown> {
  const data = JSON.parse(await readFile(file, "utf8")) as { pages: { slug: string; html?: string }[] };
  const textDir = path.join(path.dirname(file), "text");
  for (const page of data.pages) page.html = await readFile(path.join(textDir, `${page.slug}.html`), "utf8");
  return data;
}
