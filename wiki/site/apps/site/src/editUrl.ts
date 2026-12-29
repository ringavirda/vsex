// The GitHub blob URL for a page's root-relative source path (the `source`
// field build.ts writes into a page's JSON), so an "Edit this page" link
// reaches the file a reader wants to change. Null for a path this site does
// not know how to route.
const REPOSITORY = "https://github.com/ringavirda/vsex";
const LEGACY_REPOSITORY = "https://github.com/ringavirda/exmods-legacy";
const TREE_ROOTS = ["lib", "mods", "wiki"];

export function editUrl(source: string): string | null {
  const [root = "", ...rest] = source.split("/");
  if (root === "legacy") return `${LEGACY_REPOSITORY}/blob/main/${rest.join("/")}`;
  return TREE_ROOTS.includes(root) ? `${REPOSITORY}/blob/main/${source}` : null;
}
