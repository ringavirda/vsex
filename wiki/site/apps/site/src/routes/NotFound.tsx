import { Link } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import { Search } from "../components/Search.js";
import { index, keys } from "../content.js";
import { SECTION_META, SECTION_ORDER } from "../sectionMeta.js";
import { useDocumentTitle } from "../useDocumentTitle.js";

// Each section's mod homes, sections with none left out.
function modHomes() {
  return SECTION_ORDER.flatMap(({ section }) => {
    const mods = keys(section).flatMap((key) => {
      const found = index(section, key);
      return found?.pages.some((page) => page.slug === "Home") === true ? [found] : [];
    });
    return mods.length === 0 ? [] : [{ section, mods }];
  });
}

export function NotFound() {
  useDocumentTitle("Not found - exmods wiki");

  return (
    <main className="not-found">
      <h1>{STRINGS.ui.notFoundTitle}</h1>
      <Search />
      {modHomes().map(({ section, mods }) => (
        <section key={section}>
          <h2>{SECTION_META[section].title}</h2>
          <ul>
            {mods.map((mod) => (
              <li key={mod.key}>
                <Link to={`/${section}/${mod.key}/`}>{mod.title}</Link>
              </li>
            ))}
          </ul>
        </section>
      ))}
      <p>
        <Link to="/">{STRINGS.ui.notFoundBack}</Link>
      </p>
    </main>
  );
}
