import { useEffect } from "react";
import { Outlet, useLocation } from "react-router-dom";
import { Header } from "./Header.js";
import { revealHash } from "../reveal.js";

// The chrome every route shares: the header (brand, sections, search, theme
// toggle). A layout route, so exactly one header is in the tree.
export function Layout() {
  const location = useLocation();
  // The page's text is in the document by now: a route with text to fetch shows only once it has it.
  useEffect(() => revealHash(document, location.hash), [location]);
  return (
    <>
      <Header />
      <Outlet />
    </>
  );
}
