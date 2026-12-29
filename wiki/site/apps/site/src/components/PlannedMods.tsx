import { Link } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import type { Page } from "@exwiki/content";

// The planned mods as a titled group: the intro, then each page's title and summary.
export function PlannedMods({ pages, heading: Heading }: { pages: Page[]; heading: "h2" | "h3" }) {
  return (
    <section className="planned-mods">
      <Heading>{STRINGS.planned.title}</Heading>
      <p className="section-note">{STRINGS.planned.intro}</p>
      <div className="mods">
        {pages.map((page) => (
          <Link className="mod" key={page.slug} to={`/preview/${page.slug}/`}>
            <span>
              <b>{page.title}</b>
              {page.summary !== undefined && <p>{page.summary}</p>}
            </span>
          </Link>
        ))}
      </div>
    </section>
  );
}
