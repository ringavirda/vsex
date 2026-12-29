// Exports for consumers, and the exwiki-content CLI entry point (the built
// dist/index.js the package's bin points at). scripts/build-content itself
// runs src/build.ts directly through tsx; this file runs the same build when
// invoked as the compiled binary.
export * from "./sources.js";
export * from "./strings.js";
export * from "./cache.js";
export * from "./pages.js";
export * from "./generate.js";
export * from "./selectors.js";
export * from "./catalogue.js";
export * from "./naming.js";
export * from "./recipes.js";
export * from "./renders.js";
export * from "./wikiLinks.js";
export * from "./autoLinks.js";
export * from "./sidebar.js";
export * from "./redirects.js";
export * from "./library.js";
export * from "./markdown.js";
export * from "./build.js";
export * from "./plant/model.js";
export * from "./plant/drawio.js";
export * from "./plant/check.js";
export * from "./plant/directive.js";
export * from "./plant/pictures.js";

import path from "node:path";
import { fileURLToPath } from "node:url";
import { main } from "./build.js";

if (process.argv[1] !== undefined && fileURLToPath(import.meta.url) === path.resolve(process.argv[1])) {
  await main();
}
