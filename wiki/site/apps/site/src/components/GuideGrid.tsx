import type { GuideStage, PageIndex } from "@exwiki/content";
import { Tile } from "./Tile.js";
import { pageHref } from "../pageHref.js";

/**
 * The guide's steps under their goals, in the guide's order.
 *
 * @param index A key's index.
 * @returns The stages of `index.guide`; one stage with no title holding the guide pages of the key's pages when it
 *   names none; empty when the key has no guide page.
 */
export function stagesOf(index: PageIndex): GuideStage[] {
  if (index.guide !== undefined) return index.guide;
  const slugs = index.pages.filter((page) => page.kind === "guide").map((page) => page.slug);
  return slugs.length === 0 ? [] : [{ title: "", slugs }];
}

// Every step of the guide as a tile, a block for each goal; a step's number is its place in the whole guide.
export function GuideGrid({ index, stages }: { index: PageIndex; stages: GuideStage[] }) {
  let step = 0;
  return (
    <div className="guide-grid">
      {stages.map((stage) => (
        <div className="guide-stage" key={stage.title}>
          {stage.title !== "" && <h3>{stage.title}</h3>}
          <ol className="tiles">
            {stage.slugs.map((slug) => {
              step += 1;
              const page = index.pages.find((candidate) => candidate.slug === slug);
              return (
                <li key={slug}>
                  <Tile to={pageHref(index.section, index.key, slug)} title={`${step}. ${page?.title ?? slug}`} picture={page?.picture} />
                </li>
              );
            })}
          </ol>
        </div>
      ))}
    </div>
  );
}
