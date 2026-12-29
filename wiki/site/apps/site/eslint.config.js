import base from "@exwiki/config/eslint";

const node = {
  process: "readonly",
  URL: "readonly",
  console: "readonly",
  setTimeout: "readonly",
  fetch: "readonly",
  Buffer: "readonly"
};
const browser = { document: "readonly", window: "readonly", getComputedStyle: "readonly" };

// The e2e file is Node, but the functions it hands to the page run in the browser.
export default [
  ...base,
  { files: ["e2e/**/*.mjs"], languageOptions: { globals: { ...node, ...browser } } }
];
