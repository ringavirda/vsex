import { useEffect, useState } from "react";
import { Link, NavLink } from "react-router-dom";
import { STRINGS } from "@exwiki/content/strings";
import { HEADER_LINKS, SECTION_META } from "../sectionMeta.js";
import { ThemeToggle } from "./ThemeToggle.js";
import { Search } from "./Search.js";
import { IconMenu, IconSearch } from "../icons.js";

// The window event that opens the header's search field and focuses it, for a control elsewhere on a page.
export const OPEN_SEARCH = "exwiki:open-search";

// The chrome every route shares. Under 800px the section links collapse
// behind the menu button and the search field behind the search button
// (styles/base.css switches which controls show); the two buttons' state
// only matters at that width, and is otherwise ignored by the layout.
export function Header() {
  const [menuOpen, setMenuOpen] = useState(false);
  const [searchOpen, setSearchOpen] = useState(false);

  useEffect(() => {
    const open = (): void => {
      setSearchOpen(true);
      document.querySelector<HTMLInputElement>(".site-search input")?.focus();
    };
    window.addEventListener(OPEN_SEARCH, open);
    return () => window.removeEventListener(OPEN_SEARCH, open);
  }, []);

  return (
    <header className="site-header">
      <div className="site-header-bar">
        <Link to="/" className="brand" aria-label="exmods wiki home">
          <span className="brand-disc">
            <img src="/brand/emblem.png" alt="" width={36} height={36} />
          </span>
          <span className="brand-word">{STRINGS.ui.brand}</span>
        </Link>
        <nav className="site-nav" aria-label="Sections">
          {HEADER_LINKS.map(({ section, to }) => (
            <NavLink key={to} to={to} className={({ isActive }) => (isActive ? "active" : "")}>
              {SECTION_META[section].title}
            </NavLink>
          ))}
        </nav>
        <div className={searchOpen ? "site-search open" : "site-search"}>
          <Search />
        </div>
        <div className="site-header-controls">
          <button
            type="button"
            className="icon-button search-toggle"
            aria-label="Search"
            aria-expanded={searchOpen}
            onClick={() => setSearchOpen((open) => !open)}
          >
            <IconSearch />
          </button>
          <ThemeToggle />
          <button
            type="button"
            className="icon-button menu-toggle"
            aria-label="Menu"
            aria-expanded={menuOpen}
            onClick={() => setMenuOpen((open) => !open)}
          >
            <IconMenu />
          </button>
        </div>
      </div>
      {menuOpen && (
        <nav className="site-nav-mobile" aria-label="Sections">
          {HEADER_LINKS.map(({ section, to }) => (
            <NavLink key={to} to={to} onClick={() => setMenuOpen(false)}>
              {SECTION_META[section].title}
            </NavLink>
          ))}
        </nav>
      )}
    </header>
  );
}
