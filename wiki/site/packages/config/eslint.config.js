import js from "@eslint/js";
import ts from "typescript-eslint";
import reactHooks from "eslint-plugin-react-hooks";
import prettier from "eslint-config-prettier";

export default ts.config(
  js.configs.recommended,
  {
    // Scoped to TypeScript sources: without this, the type-checked chain below
    // (and its parserOptions.projectService) would also apply to plain .js
    // files such as each package's own eslint.config.js, which are not part of
    // any tsconfig "include" and would fail to parse.
    files: ["**/*.ts", "**/*.tsx"],
    extends: [...ts.configs.recommendedTypeChecked],
    languageOptions: {
      parserOptions: { projectService: true }
    },
    rules: {
      "@typescript-eslint/consistent-type-imports": "error",
      "@typescript-eslint/no-unused-vars": ["error", { argsIgnorePattern: "^_" }]
    }
  },
  {
    files: ["**/*.tsx"],
    plugins: { "react-hooks": reactHooks },
    rules: {
      "react-hooks/rules-of-hooks": "error",
      "react-hooks/exhaustive-deps": "warn"
    }
  },
  // Last, so it wins over the recommended sets above: turns off the rules whose
  // answers prettier now owns.
  prettier,
  { ignores: ["**/dist/**", "**/.turbo/**"] }
);
