import { Link } from "react-router-dom";
import { sectionNav } from "../content.js";
import { SECTION_META } from "../sectionMeta.js";
import { useDocumentTitle } from "../useDocumentTitle.js";

// The Library's front page: the section blurb, then its books, notes and other
// sources as the build grouped them.
export function LibraryHome() {
  const meta = SECTION_META.library;
  useDocumentTitle(`${meta.title} - exmods wiki`);

  return (
    <main className="section-home">
      <h1>{meta.title}</h1>
      <p className="section-note">{meta.blurb}</p>
      {(sectionNav("library") ?? []).map((group) => (
        <section key={group.title}>
          <h2>{group.title}</h2>
          <ul>
            {group.children.map((entry) => (
              <li key={entry.slug}>
                <Link to={`/library/${entry.slug}/`}>{entry.title}</Link>
              </li>
            ))}
          </ul>
        </section>
      ))}
    </main>
  );
}
