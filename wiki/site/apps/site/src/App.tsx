import { RouterProvider, createBrowserRouter, type LoaderFunctionArgs, type RouteObject } from "react-router-dom";
import type { Section } from "@exwiki/content";
import { Layout } from "./components/Layout.js";
import { Landing } from "./routes/Landing.js";
import { SectionHome } from "./routes/SectionHome.js";
import { LibraryHome } from "./routes/LibraryHome.js";
import { LibraryPage, SectionPage } from "./routes/SectionPage.js";
import { KeyHome } from "./routes/KeyHome.js";
import { KindIndex } from "./routes/KindIndex.js";
import { ModLibrary } from "./routes/ModLibrary.js";
import { Wiki } from "./routes/Wiki.js";
import { NotFound } from "./routes/NotFound.js";
import { loadText, page as pageOf, sectionPages } from "./content.js";
import { SECTION_ORDER } from "./sectionMeta.js";

type Router = ReturnType<typeof createBrowserRouter>;

// The loader and error element of a route whose page text is fetched before
// the route shows: the page on screen stays until the text has arrived, and a
// text that cannot be fetched shows the not-found page.
function textRoute(load: (args: LoaderFunctionArgs) => Promise<null>): Pick<RouteObject, "loader" | "errorElement"> {
  return { loader: load, errorElement: <NotFound /> };
}

function keyText(section: Section, home: boolean) {
  return async ({ params }: LoaderFunctionArgs): Promise<null> => {
    const key = params["key"];
    const slug = home ? "Home" : (params["*"] ?? "").replace(/\/$/, "");
    if (key !== undefined && pageOf(section, key, slug) !== undefined) await loadText(section, key, slug);
    return null;
  };
}

// `slug` is fixed for a route of its own; the Library's book and note routes
// take theirs from `:id` and `:slug`.
function sectionText(section: Section, slug?: string) {
  return async ({ params }: LoaderFunctionArgs): Promise<null> => {
    const own = slug ?? (params["id"] !== undefined ? params["id"] : `notes/${params["slug"] ?? ""}`);
    await loadText(section, null, own);
    return null;
  };
}

// Exported so a test builds this same route table after setting its fixture
// content. Layout is the root, so the header mounts once above every page. A
// key's pages are one splat route: a slug carries its own path
// (`structures/door`, `blocks/mill/handmill`). A section's own pages are one
// static route each, which outranks `/<section>/:key/`. The Library is not in
// `SECTION_ORDER`, so its pages have routes of their own. `textLoaders` gives
// the routes that show a page's text a loader for it; a test with its html
// inline leaves it off.
export function appRoutes(textLoaders = false): RouteObject[] {
  const withText = (load: (args: LoaderFunctionArgs) => Promise<null>) => (textLoaders ? textRoute(load) : {});
  const sectionRoutes = SECTION_ORDER.flatMap(({ section }) =>
    sectionPages(section).map((page) => ({
      path: `/${section}/${page.slug}/`,
      element: <SectionPage section={section} slug={page.slug} />,
      ...withText(sectionText(section, page.slug))
    }))
  );
  const keyRoutes = (section: Section) => [
    { path: `/${section}/:key/`, element: <KeyHome section={section} />, ...withText(keyText(section, true)) },
    ...(["machines", "stations", "parts", "materials"] as const).map((kind) => ({
      path: `/${section}/:key/${kind}/`,
      element: <KindIndex section={section} kind={kind} />
    })),
    { path: `/${section}/:key/library/`, element: <ModLibrary section={section} /> },
    {
      path: `/${section}/:key/library/:id/`,
      element: <ModLibrary section={section} />,
      ...withText(sectionText("library"))
    },
    { path: `/${section}/:key/*`, element: <Wiki section={section} />, ...withText(keyText(section, false)) }
  ];
  return [
    {
      element: <Layout />,
      children: [
        { path: "/", element: <Landing /> },
        ...sectionRoutes,
        { path: "/library/", element: <LibraryHome /> },
        {
          path: "/library/sources/",
          element: <SectionPage section="library" slug="sources" />,
          ...withText(sectionText("library", "sources"))
        },
        {
          path: "/library/notes/:slug/",
          element: <LibraryPage prefix="notes/" />,
          ...withText(sectionText("library"))
        },
        { path: "/library/:id/", element: <LibraryPage prefix="" />, ...withText(sectionText("library")) },
        { path: "/modders/", element: <SectionHome section="modders" /> },
        ...keyRoutes("modders"),
        { path: "/current/", element: <SectionHome section="current" /> },
        ...keyRoutes("current"),
        { path: "/preview/", element: <SectionHome section="preview" /> },
        ...keyRoutes("preview"),
        { path: "*", element: <NotFound /> }
      ]
    }
  ];
}

export const routes: RouteObject[] = appRoutes();

// The router of the running site, its first page's text already loading.
export function createAppRouter(): Router {
  return createBrowserRouter(appRoutes(true));
}

export function App({ router }: { router: Router }) {
  return <RouterProvider router={router} />;
}
